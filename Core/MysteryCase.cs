using System.Security.Cryptography;

namespace Poolshark.Core;

public enum CaseStage { Move, Inquiry, Refute, Verdict, Closed }
public sealed record CaseTheory(int Suspect,int Item,int Location);
public sealed record CaseEvidence(int Category,int Index);
public sealed record CaseDisclosure(int Seat,CaseEvidence Card);
public sealed record CaseEvent(int Investigator,CaseTheory Theory,int? RefutedBy,bool Accusation);
public sealed record MysteryView(CaseStage Stage,int Actor,int[] Locations,int Roll,int[] Destinations,int? Shortcut,
    CaseTheory? Pending,CaseEvent[] Log,CaseEvidence[]? Hand,CaseDisclosure[]? Disclosures,
    CaseEvidence[]? ReplyOptions,CaseTheory? Solution,bool[] Eliminated,bool CanStay=false);

public sealed partial class BoardGame
{
    public const string MysteryTitle="The Final Final Fantasy";
    public static IReadOnlyList<string> CaseSuspects {get;}=Array.AsReadOnly(new[]{
        "Mara Vale","Nico Bell","Imani Cross","Felix Strand","Tessa Quill","Ren Oakes"});
    public static IReadOnlyList<string> CaseItems {get;}=Array.AsReadOnly(new[]{
        "Dagger","Spear","Torch","Spellbook","Sword","Rope"});
    public static IReadOnlyList<string> CaseLocations=>CaseBoard.Names;
    private List<CaseEvidence>[] caseHands=[];
    private List<CaseDisclosure>[] caseDisclosures=[];
    private int[] casePositions=[];
    private bool[] caseCalledIn=[];
    private bool[] caseEliminated=[];
    private readonly List<CaseEvent> caseLog=[];
    private CaseTheory? caseSolution,casePending;
    private CaseStage caseStage;
    private int caseRoll,caseRespondent=-1;
    public int ActionSeat=>kind==BoardGameKind.Quips?QuipActor:kind==BoardGameKind.Guild?GuildActor:kind==BoardGameKind.Mystery&&caseStage==CaseStage.Refute?caseRespondent:turn;
    public bool AwaitingCaseResponse=>kind==BoardGameKind.Mystery&&caseStage==CaseStage.Refute;

    private void InitializeMystery()
    {
        caseHands=Enumerable.Range(0,seats).Select(_=>new List<CaseEvidence>()).ToArray();
        caseDisclosures=Enumerable.Range(0,seats).Select(_=>new List<CaseDisclosure>()).ToArray();
        casePositions=[0,2,6,8,1,7];
        caseCalledIn=new bool[seats];
        caseEliminated=new bool[seats];
        caseSolution=new(RandomNumberGenerator.GetInt32(CaseSuspects.Count),RandomNumberGenerator.GetInt32(CaseItems.Count),
            RandomNumberGenerator.GetInt32(CaseLocations.Count));
        var excluded=Evidence(caseSolution).ToHashSet();
        var deck=new[]{CaseSuspects.Count,CaseItems.Count,CaseLocations.Count}
            .SelectMany((count,category)=>Enumerable.Range(0,count).Select(i=>new CaseEvidence(category,i)))
            .Where(card=>!excluded.Contains(card)).ToArray();
        for(int i=deck.Length-1;i>0;i--)
        {
            int j=RandomNumberGenerator.GetInt32(i+1);
            (deck[i],deck[j])=(deck[j],deck[i]);
        }
        int first=RandomNumberGenerator.GetInt32(seats);
        for(int i=0;i<deck.Length;i++)caseHands[(first+i)%seats].Add(deck[i]);
        caseStage=CaseStage.Move;
    }

    public static string EvidenceName(CaseEvidence card)=>(card.Category switch
    {0=>CaseSuspects,1=>CaseItems,_=>CaseLocations})[card.Index];
    private static CaseEvidence[] Evidence(CaseTheory theory)=>
        [new(0,theory.Suspect),new(1,theory.Item),new(2,theory.Location)];
    private static bool ValidTheory(CaseTheory? theory)=>theory is not null&&theory.Suspect>=0&&theory.Suspect<CaseSuspects.Count&&
        theory.Item>=0&&theory.Item<CaseItems.Count&&theory.Location>=0&&theory.Location<CaseLocations.Count;

    private int[] CaseDestinations()
    {
        if(caseStage!=CaseStage.Move||caseRoll==0)return [];
        return CaseBoard.Reachable(casePositions[turn],caseRoll).Keys.Order().ToArray();
    }

    private MysteryView GetMysteryView(int viewer)
    {
        bool seated=viewer>=0&&viewer<seats;
        return new(caseStage,ActionSeat,casePositions.Take(seats).ToArray(),caseRoll,CaseDestinations(),
            caseStage==CaseStage.Move&&caseRoll==0&&CaseBoard.Shortcut(casePositions[turn]) is int shortcut?shortcut:null,
            casePending,[..caseLog],seated&&!conceded[viewer]?caseHands[viewer].ToArray():null,
            seated&&!conceded[viewer]?caseDisclosures[viewer].ToArray():null,
            seated&&viewer==caseRespondent&&casePending is not null?MatchingEvidence(viewer):null,
            finished?caseSolution:null,[..caseEliminated],caseStage==CaseStage.Move&&caseRoll==0&&caseCalledIn[turn]);
    }

    private CaseEvidence[] MatchingEvidence(int seat)=>
        casePending is null?[]:Evidence(casePending).Where(caseHands[seat].Contains).ToArray();

    private void EndCaseTurn()
    {
        casePending=null;caseRespondent=-1;caseRoll=0;
        if(Enumerable.Range(0,seats).All(i=>conceded[i]||caseEliminated[i]))
        {finished=true;caseStage=CaseStage.Closed;message="The case went unsolved.";return;}
        do {AdvanceTurn();}while(caseEliminated[turn]);
        caseStage=CaseStage.Move;
    }

    public bool AutoRefuteCase()
    {
        if(!AwaitingCaseResponse||caseRespondent<0)return false;
        var choices=MatchingEvidence(caseRespondent);
        if(choices.Length==0)return false;
        ResolveEvidence(choices[RandomNumberGenerator.GetInt32(choices.Length)]);
        return true;
    }

    private void ResolveEvidence(CaseEvidence evidence)
    {
        var disclosure=new CaseDisclosure(caseRespondent,evidence);
        if(!caseDisclosures[turn].Contains(disclosure))caseDisclosures[turn].Add(disclosure);
        LogCase(new(turn,casePending!,caseRespondent,false));
        message=$"Seat {caseRespondent+1} disproved Seat {turn+1}'s inquiry.";
        EndCaseTurn();
    }

    private void LogCase(CaseEvent entry)
    {
        if(caseLog.Count==60)caseLog.RemoveAt(0);
        caseLog.Add(entry);
    }

    private bool ApplyMystery(int seat,BoardMove move,out string error)
    {
        error="That action is unavailable in this stage.";
        if(finished||!Active(seat))return false;
        if(move.Kind=="concede")
        {
            conceded[seat]=true;message=$"Seat {seat+1} conceded.";
            if(seat==turn||Enumerable.Range(0,seats).All(i=>conceded[i]||caseEliminated[i]))EndCaseTurn();
            else if(seat==caseRespondent)AutoRefuteCase();
            return true;
        }
        if(seat!=ActionSeat)return false;
        if(caseStage==CaseStage.Refute)
        {
            if(move.Kind!="refute"||move.Evidence is not { } evidence||!MatchingEvidence(seat).Contains(evidence))return false;
            ResolveEvidence(evidence);return true;
        }
        if(caseEliminated[seat])return false;
        if(move.Kind=="accuse"&&ValidTheory(move.Theory))
        {
            LogCase(new(seat,move.Theory!,null,true));
            if(move.Theory==caseSolution)
            {
                scores[seat]=1;finished=true;caseStage=CaseStage.Closed;casePending=null;
                message=$"Seat {seat+1} solved the case.";
            }
            else
            {
                caseEliminated[seat]=true;
                message=$"Seat {seat+1} made an incorrect accusation and can still answer inquiries.";
                EndCaseTurn();
            }
            return true;
        }
        if(caseStage==CaseStage.Move)
        {
            if(move.Kind=="roll"&&caseRoll==0)
            {caseRoll=RandomNumberGenerator.GetInt32(1,7);RecordDiceRoll(seat,move,[caseRoll]);caseCalledIn[seat]=false;return true;}
            if(move.Kind=="move"&&CaseDestinations().Contains(move.Value)||
               move.Kind=="shortcut"&&caseRoll==0&&CaseBoard.Shortcut(casePositions[seat]) is int next&&move.Value==next)
            {
                casePositions[seat]=move.Value;caseCalledIn[seat]=false;
                if(CaseBoard.IsRoom(move.Value))caseStage=CaseStage.Inquiry;
                else EndCaseTurn();
                return true;
            }
            if(move.Kind=="stay"&&caseRoll==0&&caseCalledIn[seat])
            {caseCalledIn[seat]=false;caseStage=CaseStage.Inquiry;return true;}
            return false;
        }
        if(caseStage==CaseStage.Verdict&&move.Kind=="pass"){EndCaseTurn();return true;}
        if(caseStage!=CaseStage.Inquiry||move.Kind!="inquire"||!ValidTheory(move.Theory)||move.Theory!.Location!=casePositions[seat])
            return false;
        var theory=move.Theory;
        if(theory.Suspect<seats&&theory.Suspect!=seat&&casePositions[theory.Suspect]!=theory.Location)
        {casePositions[theory.Suspect]=theory.Location;caseCalledIn[theory.Suspect]=true;}
        casePending=theory;
        for(int offset=1;offset<seats;offset++)
        {
            int candidate=(turn+offset)%seats;
            if(MatchingEvidence(candidate).Length==0)continue;
            caseRespondent=candidate;caseStage=CaseStage.Refute;
            message=$"Seat {candidate+1} can disprove the inquiry.";
            if(conceded[candidate])AutoRefuteCase();
            return true;
        }
        LogCase(new(turn,theory,null,false));
        casePending=null;caseStage=CaseStage.Verdict;message="Nobody disproved the inquiry.";
        return true;
    }

    private BoardMove ChooseMysteryMove(ComputerSkill skill,Random rng)
    {
        if(caseStage==CaseStage.Refute)
        {
            var cards=MatchingEvidence(caseRespondent);
            return new("refute",Evidence:cards[rng.Next(cards.Length)]);
        }
        var known=caseHands[turn].Concat(caseDisclosures[turn].Select(d=>d.Card)).ToHashSet();
        // An unanswered inquiry by this investigator rules in every named
        // item that the investigator does not already hold.
        var proved=caseLog.Where(e=>!e.Accusation&&e.Investigator==turn&&e.RefutedBy is null)
            .SelectMany(e=>Evidence(e.Theory)).Where(c=>!known.Contains(c)).ToHashSet();
        int[] Options(int category,int count)
        {
            var all=Enumerable.Range(0,count).Where(i=>!known.Contains(new(category,i))).ToArray();
            var confirmed=all.Where(i=>proved.Contains(new(category,i))).ToArray();
            return confirmed.Length==1&&skill!=ComputerSkill.Beginner?confirmed:all;
        }
        var suspects=Options(0,CaseSuspects.Count);
        var items=Options(1,CaseItems.Count);
        var locations=Options(2,CaseLocations.Count);
        if(suspects.Length==1&&items.Length==1&&locations.Length==1)
            return new("accuse",Theory:new(suspects[0],items[0],locations[0]));
        if(caseStage==CaseStage.Verdict)
        {
            int chance=skill switch {ComputerSkill.Beginner=>12,ComputerSkill.Intermediate=>7,_=>4};
            if(caseLog.Count>=8&&rng.Next(chance)==0)
                return new("accuse",Theory:new(suspects[rng.Next(suspects.Length)],items[rng.Next(items.Length)],locations[rng.Next(locations.Length)]));
            return new("pass");
        }
        if(caseStage==CaseStage.Move)
        {
            if(caseRoll==0)
            {
                if(caseLog.Count>=32&&rng.Next(8)==0)
                    return new("accuse",Theory:new(suspects[rng.Next(suspects.Length)],items[rng.Next(items.Length)],locations[rng.Next(locations.Length)]));
                if(caseCalledIn[turn]&&locations.Contains(casePositions[turn]))return new("stay");
                if(CaseBoard.Shortcut(casePositions[turn]) is int shortcut&&locations.Contains(shortcut)&&rng.Next(3)==0)
                    return new("shortcut",shortcut);
                return new("roll");
            }
            var destinations=CaseDestinations();
            var preferred=destinations.Where(locations.Contains).ToArray();
            if(preferred.Length==0&&skill!=ComputerSkill.Beginner)
            {
                var nearest=destinations.Select(node=>(Node:node,Distance:CaseBoard.Reachable(node,CaseBoard.Width*CaseBoard.Height)
                    .Where(pair=>locations.Contains(pair.Key)).Select(pair=>pair.Value).DefaultIfEmpty(1000).Min())).ToArray();
                int best=nearest.Min(entry=>entry.Distance);
                preferred=nearest.Where(entry=>entry.Distance==best).Select(entry=>entry.Node).ToArray();
            }
            if(preferred.Length==0||skill==ComputerSkill.Beginner)preferred=destinations;
            return new("move",preferred[rng.Next(preferred.Length)]);
        }
        return new("inquire",Theory:new(suspects[rng.Next(suspects.Length)],items[rng.Next(items.Length)],casePositions[turn]));
    }
}
