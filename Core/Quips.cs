using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Poolshark.Core;

[Flags]
public enum QuipPack { Tavern=1, Eorzea=2, Improv=4, Library=8, All=15 }
public enum QuipPhase { Submit, Judge, Reveal }
public sealed record QuipPrompt(string Text,int Pick);
public sealed record QuipCard(int Id,string Text);
public sealed record QuipEntry(int Id,string[] Answers,int? Seat=null);
public sealed record QuipView(int Round,int Judge,int Actor,QuipPhase Phase,QuipPrompt Prompt,
    bool[] Submitted,QuipCard[]? Hand,QuipEntry[] Entries,int? Winner,int Target,QuipPack Packs,int? ActionMs)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public long ReceivedAt { get; init; }
}

public sealed partial class BoardGame
{
    public const string QuipsTitle="Cards Against Eorzea";
    public static bool ValidQuipOptions(QuipPack packs,int target,int timer)
        =>packs!=0&&(packs&~QuipPack.All)==0&&target is >=3 and <=20&&timer is 0 or 30 or 45 or 60 or 90;

    public static readonly (QuipPack Pack,string Name,string Resource)[] QuipPackCatalog=
    [
        (QuipPack.Tavern,"Tavern Tales","tavern"),
        (QuipPack.Eorzea,"Eorzea After Dark","eorzea"),
        (QuipPack.Improv,"Community Improv","improv"),
        (QuipPack.Library,"Community Library","library")
    ];
    private static string[] ReadQuipFile(string resource)
    {
        using var stream=typeof(BoardGame).Assembly.GetManifestResourceStream("Poolshark.Quips."+resource+".txt")!;
        using var reader=new StreamReader(stream);
        return reader.ReadToEnd().Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
    }
    private static QuipPrompt ParseQuipPrompt(string text)
    {
        int tab=text.IndexOf('\t');
        if(tab>0&&int.TryParse(text[..tab],out int pick)&&pick is >=1 and <=3)
            return new(text[(tab+1)..],pick);
        return new(text,Math.Clamp(Regex.Matches(text,"_+").Count,1,3));
    }
    private static readonly Lazy<(QuipPack Pack,QuipPrompt[] Prompts,string[] Answers)[]> QuipDecks=new(()=>
        QuipPackCatalog.Select(p=>(p.Pack,ReadQuipFile(p.Resource+"-calls")
            .Select(ParseQuipPrompt).ToArray(),
            ReadQuipFile(p.Resource+"-responses"))).ToArray());
    public static (int Prompts,int Answers) QuipPackSize(QuipPack packs)
    {
        var decks=QuipDecks.Value.Where(d=>packs.HasFlag(d.Pack));
        return (decks.SelectMany(d=>d.Prompts).Distinct().Count(),decks.SelectMany(d=>d.Answers).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    private List<int>[] quipHands=[];
    private readonly List<int> quipDraw=[],quipDiscard=[],quipPromptDraw=[];
    private QuipPrompt[] quipPrompts=[];
    private string[] quipAnswers=[];
    private readonly Dictionary<int,int[]> quipPlayed=[];
    private int[] quipOrder=[];
    private QuipPack quipPacks;
    private QuipPhase quipPhase;
    private int quipRound,quipPrompt,quipTarget,quipTimer;
    private int? quipWinner;
    private long quipDeadline;

    private static int TakeQuip(List<int> deck)
    {
        int index=RandomNumberGenerator.GetInt32(deck.Count);
        int item=deck[index];deck[index]=deck[^1];deck.RemoveAt(deck.Count-1);
        return item;
    }
    private void InitializeQuips(QuipPack packs,int target,int timer)
    {
        quipPacks=packs;quipTarget=target;quipTimer=timer;
        var selected=QuipDecks.Value.Where(d=>packs.HasFlag(d.Pack));
        quipPrompts=selected.SelectMany(d=>d.Prompts).Distinct().ToArray();
        quipAnswers=selected.SelectMany(d=>d.Answers).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        quipDraw.AddRange(Enumerable.Range(0,quipAnswers.Length));
        quipHands=Enumerable.Range(0,seats).Select(_=>new List<int>()).ToArray();
        for(int seat=0;seat<seats;seat++)FillQuipHand(seat);
        NextQuipRound();
    }
    private void FillQuipHand(int seat)
    {
        while(quipHands[seat].Count<10)
        {
            if(quipDraw.Count==0){quipDraw.AddRange(quipDiscard);quipDiscard.Clear();}
            if(quipDraw.Count==0)break;
            quipHands[seat].Add(TakeQuip(quipDraw));
        }
    }
    private void BeginQuipPhase(QuipPhase phase)
    {
        quipPhase=phase;
        ResetQuipTimer();
    }
    public void ResetQuipTimer()=>quipDeadline=Environment.TickCount64+quipTimer*1000L;
    private void NextQuipRound()
    {
        foreach(var cards in quipPlayed.Values)quipDiscard.AddRange(cards);
        quipPlayed.Clear();quipOrder=[];quipWinner=null;
        for(int seat=0;seat<seats;seat++)if(Active(seat))FillQuipHand(seat);
        if(quipPromptDraw.Count==0)quipPromptDraw.AddRange(Enumerable.Range(0,quipPrompts.Length));
        quipPrompt=TakeQuip(quipPromptDraw);
        quipRound++;
        BeginQuipPhase(QuipPhase.Submit);
        message=$"Round {quipRound}. Seat {turn+1} judges.";
    }
    private bool QuipCanSubmit(int seat)=>Active(seat)&&seat!=turn&&!quipPlayed.ContainsKey(seat)&&quipPhase==QuipPhase.Submit;
    private int QuipActor=>quipPhase==QuipPhase.Submit?Enumerable.Range(0,seats).FirstOrDefault(QuipCanSubmit,turn):turn;
    private void CheckQuipSubmissions()
    {
        if(Enumerable.Range(0,seats).Any(QuipCanSubmit))return;
        var anonymous=quipPlayed.Keys.ToList();
        var order=new List<int>();
        while(anonymous.Count>0)order.Add(TakeQuip(anonymous));
        quipOrder=order.ToArray();
        BeginQuipPhase(QuipPhase.Judge);
        message="Answers are anonymous. The judge chooses a favorite.";
    }
    private QuipView QuipSnapshot(int viewer)
    {
        var hand=Active(viewer)?quipHands[viewer].Select(id=>new QuipCard(id,quipAnswers[id])).ToArray():null;
        QuipEntry[] entries=quipPhase==QuipPhase.Submit?[]:quipOrder.Select((seat,id)=>
            new QuipEntry(id,quipPlayed[seat].Select(card=>quipAnswers[card]).ToArray(),quipPhase==QuipPhase.Reveal?seat:null)).ToArray();
        return new(quipRound,turn,QuipActor,quipPhase,quipPrompts[quipPrompt],
            Enumerable.Range(0,seats).Select(quipPlayed.ContainsKey).ToArray(),hand,entries,quipWinner,quipTarget,quipPacks,
            quipTimer>0&&!finished?(int)Math.Clamp(quipDeadline-Environment.TickCount64,0,int.MaxValue):null);
    }
    private bool ApplyQuip(int seat,BoardMove move,out string error)
    {
        error="That card action is no longer available.";
        if(finished||!Active(seat))return false;
        if(move.Kind=="concede")
        {
            conceded[seat]=true;
            quipDiscard.AddRange(quipHands[seat]);quipHands[seat].Clear();
            if(Enumerable.Range(0,seats).Count(Active)<3)
            {
                finished=true;message="The party ended after a concession.";return true;
            }
            if(seat==turn){AdvanceTurn();NextQuipRound();}
            else if(quipPhase!=QuipPhase.Reveal)
            {
                if(quipPlayed.Remove(seat,out var cards))quipDiscard.AddRange(cards);
                if(quipPhase==QuipPhase.Submit)CheckQuipSubmissions();
                else if(quipPhase==QuipPhase.Judge)quipOrder=quipOrder.Where(s=>s!=seat).ToArray();
            }
            return true;
        }
        if(move.Kind=="quip-submit"&&move.Value==quipRound&&QuipCanSubmit(seat)&&move.Choices is {} ids&&
            ids.Length==quipPrompts[quipPrompt].Pick&&ids.Distinct().Count()==ids.Length&&ids.All(quipHands[seat].Contains))
        {
            quipPlayed.Add(seat,ids.ToArray());
            foreach(int id in ids)quipHands[seat].Remove(id);
            CheckQuipSubmissions();
            return true;
        }
        if(seat!=turn)return false;
        if(move.Kind=="quip-judge"&&quipPhase==QuipPhase.Judge&&move.Value>=0&&move.Value<quipOrder.Length)
        {
            int winner=quipOrder[move.Value];
            quipWinner=winner;scores[winner]++;
            message=$"Seat {winner+1} wins the round!";
            BeginQuipPhase(QuipPhase.Reveal);
            if(scores[winner]>=quipTarget)finished=true;
            return true;
        }
        if(move.Kind=="quip-next"&&quipPhase==QuipPhase.Reveal)
        { AdvanceTurn();NextQuipRound();return true; }
        return false;
    }
    public bool TickQuipTimer()
    {
        if(kind!=BoardGameKind.Quips||finished||quipTimer==0||Environment.TickCount64<quipDeadline)return false;
        // Submit a random legal response or advance the judge on expiry. The
        // phase is authoritative and each absent response is resolved once.
        if(quipPhase==QuipPhase.Submit)
        {
            foreach(int seat in Enumerable.Range(0,seats).Where(QuipCanSubmit).ToArray())
                Apply(seat,ChooseQuipMove(ComputerSkill.Beginner,Random.Shared,seat),out _);
            return true;
        }
        return Apply(turn,ChooseQuipMove(ComputerSkill.Beginner,Random.Shared,turn),out _);
    }
    private BoardMove ChooseQuipMove(ComputerSkill skill,Random random,int seat)
    {
        var prompt=quipPrompts[quipPrompt];
        // More experienced CPU players favor answers with a punchier rhythm.
        // Judges score anonymous text only, so who authored it is irrelevant.
        double Quality(string text)=>skill==ComputerSkill.Beginner?random.NextDouble():
            Math.Clamp(1-Math.Abs(text.Length-35)/65d,0,1)*(skill==ComputerSkill.Advanced?2:1)+random.NextDouble();
        return quipPhase switch
        {
            QuipPhase.Submit=>new("quip-submit",quipRound,Choices:quipHands[seat].OrderByDescending(id=>Quality(quipAnswers[id])).Take(prompt.Pick).ToArray()),
            QuipPhase.Judge=>new("quip-judge",Enumerable.Range(0,quipOrder.Length).OrderByDescending(id=>Quality(string.Join(" ",quipPlayed[quipOrder[id]].Select(card=>quipAnswers[card])))).First()),
            _=>new("quip-next")
        };
    }
}