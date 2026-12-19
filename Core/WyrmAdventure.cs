using System.Security.Cryptography;

namespace Poolshark.Core;

public enum WyrmAdventureEffect { Advance, Retreat, NextWaygate, PreviousWyrm, Bravery, OpponentAdvance, OpponentRetreat, Swap }
public sealed record WyrmAdventureCard(string Title,string Description,WyrmAdventureEffect Effect,int Steps=0);
public sealed record WyrmMovement(int Seat,int Start,int Landing,int End,bool BraverySpent=false);
public sealed record WyrmAdventureView(int Remaining,int Discarded,bool[] Bravery,WyrmAdventureCard? Card,int Drawer,int Target,bool Pending,string Result,
    long CardRollNumber,long ResolutionNumber,WyrmMovement[] Movements,bool ProtectionGained);
public sealed record WyrmView(int[] Positions,int[] Tokens,bool[] HasRolled,int Roll,int Rider,int Start,int Landing,int End,long RollNumber,
    WyrmAdventureView? Adventure=null,bool BraverySpent=false);

public sealed partial class BoardGame
{
    public static readonly IReadOnlyDictionary<int,int> Waygates=new Dictionary<int,int>{{4,24},{12,36},{20,42},{31,52},{45,66},{61,82},{75,93}};
    public static readonly IReadOnlyDictionary<int,int> WyrmSlides=new Dictionary<int,int>{{18,6},{34,14},{48,27},{57,39},{69,47},{83,60},{97,76}};
    public static IReadOnlyList<WyrmAdventureCard> WyrmAdventureCards {get;}=Array.AsReadOnly(new WyrmAdventureCard[]
    {
        new("A Helpful Guide","Advance 2 spaces.",WyrmAdventureEffect.Advance,2),
        new("Tailwind","Advance 3 spaces.",WyrmAdventureEffect.Advance,3),
        new("Secret Footpath","Advance 4 spaces.",WyrmAdventureEffect.Advance,4),
        new("Traveler's Blessing","Advance 5 spaces.",WyrmAdventureEffect.Advance,5),
        new("Winds of Fortune","Advance 6 spaces.",WyrmAdventureEffect.Advance,6),
        new("Swift Chocobo","Advance 7 spaces.",WyrmAdventureEffect.Advance,7),
        new("Loose Cobblestones","Retreat 2 spaces.",WyrmAdventureEffect.Retreat,2),
        new("Lost Map","Retreat 3 spaces.",WyrmAdventureEffect.Retreat,3),
        new("Forest Detour","Retreat 4 spaces.",WyrmAdventureEffect.Retreat,4),
        new("Storm at the Crossing","Retreat 5 spaces.",WyrmAdventureEffect.Retreat,5),
        new("Fae Trickery","Retreat 6 spaces.",WyrmAdventureEffect.Retreat,6),
        new("Mountain Avalanche","Retreat 7 spaces.",WyrmAdventureEffect.Retreat,7),
        new("Wayfarer's Compass","Travel to the next waygate and emerge at its exit. If none remains, advance 2 spaces.",WyrmAdventureEffect.NextWaygate),
        new("Ancient Aetheryte","Travel to the next waygate and emerge at its exit. If none remains, advance 2 spaces.",WyrmAdventureEffect.NextWaygate),
        new("Portal Whisper","Travel to the next waygate and emerge at its exit. If none remains, advance 2 spaces.",WyrmAdventureEffect.NextWaygate),
        new("Wyrm's Wrath","Return to the previous wyrm and follow its slide. If none lies behind you, retreat 2 spaces.",WyrmAdventureEffect.PreviousWyrm),
        new("A Wyrm's Summons","Return to the previous wyrm and follow its slide. If none lies behind you, retreat 2 spaces.",WyrmAdventureEffect.PreviousWyrm),
        new("Dragon's Mischief","Return to the previous wyrm and follow its slide. If none lies behind you, retreat 2 spaces.",WyrmAdventureEffect.PreviousWyrm),
        new("Potion of Bravery","Gain protection from the next wyrm slide.",WyrmAdventureEffect.Bravery),
        new("Potion of Bravery","Gain protection from the next wyrm slide.",WyrmAdventureEffect.Bravery),
        new("Potion of Bravery","Gain protection from the next wyrm slide.",WyrmAdventureEffect.Bravery),
        new("Potion of Bravery","Gain protection from the next wyrm slide.",WyrmAdventureEffect.Bravery),
        new("Friendly Fae","Choose an opponent to advance 2 spaces.",WyrmAdventureEffect.OpponentAdvance,2),
        new("A Traveler's Gift","Choose an opponent to advance 3 spaces.",WyrmAdventureEffect.OpponentAdvance,3),
        new("Blessing of Speed","Choose an opponent to advance 4 spaces.",WyrmAdventureEffect.OpponentAdvance,4),
        new("Fae Mischief","Choose an opponent to retreat 2 spaces.",WyrmAdventureEffect.OpponentRetreat,2),
        new("Tangled Path","Choose an opponent to retreat 3 spaces.",WyrmAdventureEffect.OpponentRetreat,3),
        new("Illusionary Road","Choose an opponent to retreat 4 spaces.",WyrmAdventureEffect.OpponentRetreat,4),
        new("Fateful Exchange","Swap places with an opponent.",WyrmAdventureEffect.Swap),
        new("Mirror of Fate","Swap places with an opponent.",WyrmAdventureEffect.Swap)
    });

    private int[] wyrmPositions=[],wyrmTokens=[];
    private bool[] wyrmHasRolled=[],wyrmBravery=[];
    private int wyrmRoll,wyrmRider=-1,wyrmStart,wyrmLanding,wyrmEnd;
    private long wyrmRollNumber,wyrmCardRollNumber,wyrmResolutionNumber;
    private bool wyrmBraverySpent,wyrmCardPending,wyrmProtectionGained;
    private int wyrmDrawer=-1,wyrmTarget=-1;
    private WyrmAdventureCard? wyrmCard;
    private string wyrmCardResult="";
    private WyrmMovement[] wyrmCardMovements=[];
    private readonly List<WyrmAdventureCard> wyrmDeck=[],wyrmDiscard=[];

    private void InitializeWyrms()
    {
        wyrmPositions=new int[seats];wyrmTokens=Enumerable.Range(0,seats).ToArray();
        wyrmHasRolled=new bool[seats];wyrmBravery=new bool[seats];
        wyrmDeck.AddRange(WyrmAdventureCards);ShuffleWyrmDeck();
    }
    private void ShuffleWyrmDeck()
    {
        for(int i=wyrmDeck.Count-1;i>0;i--)
        {
            int j=RandomNumberGenerator.GetInt32(i+1);
            (wyrmDeck[i],wyrmDeck[j])=(wyrmDeck[j],wyrmDeck[i]);
        }
    }
    private WyrmView WyrmSnapshot()=>new([..wyrmPositions],[..wyrmTokens],[..wyrmHasRolled],wyrmRoll,wyrmRider,wyrmStart,wyrmLanding,wyrmEnd,wyrmRollNumber,
        new(wyrmDeck.Count,wyrmDiscard.Count,[..wyrmBravery],wyrmCard,wyrmDrawer,wyrmTarget,wyrmCardPending,wyrmCardResult,
            wyrmCardRollNumber,wyrmResolutionNumber,[..wyrmCardMovements],wyrmProtectionGained),wyrmBraverySpent);

    private static bool TargetsOpponent(WyrmAdventureEffect effect)=>effect is WyrmAdventureEffect.OpponentAdvance or WyrmAdventureEffect.OpponentRetreat or WyrmAdventureEffect.Swap;
    private int[] WyrmOpponents(int seat)=>Enumerable.Range(0,seats).Where(i=>i!=seat&&Active(i)).ToArray();
    private int WyrmLandingAfter(int seat,int steps)
    {
        int destination=wyrmPositions[seat]+steps;
        return destination>100?wyrmPositions[seat]:Math.Max(0,destination);
    }
    private int PredictedWyrmEnd(int seat,int landing)
        =>landing==wyrmPositions[seat]?landing:Waygates.GetValueOrDefault(landing,wyrmBravery[seat]?landing:WyrmSlides.GetValueOrDefault(landing,landing));
    private WyrmMovement MoveWyrm(int seat,int landing)
    {
        int start=wyrmPositions[seat];
        bool spent=landing!=start&&WyrmSlides.ContainsKey(landing)&&wyrmBravery[seat];
        int end=PredictedWyrmEnd(seat,landing);
        if(spent)wyrmBravery[seat]=false;
        wyrmPositions[seat]=end;
        return new(seat,start,landing,end,spent);
    }
    private string DescribeWyrmMove(WyrmMovement movement)
        => $"Seat {movement.Seat+1}: {movement.Start} → {movement.End}."+
           (movement.BraverySpent?" Bravery blocked the wyrm!":movement.Landing!=movement.End?(movement.End>movement.Landing?" Waygate!":" Wyrm!"):"");

    private void EndWyrmTurn()
    {
        int winner=Array.FindIndex(wyrmPositions,n=>n==100);
        if(winner>=0)
        {
            string result=message;ClassicWin(winner);message=result+" "+message;
        }
        else AdvanceTurn();
    }
    private void DiscardWyrmCard()
    {
        if(wyrmCard is not null)wyrmDiscard.Add(wyrmCard);
        wyrmCardPending=false;
    }
    private void DrawWyrmCard(int seat)
    {
        if(wyrmDeck.Count==0)
        {
            wyrmDeck.AddRange(wyrmDiscard);wyrmDiscard.Clear();ShuffleWyrmDeck();
        }
        int last=wyrmDeck.Count-1;
        wyrmCard=wyrmDeck[last];wyrmDeck.RemoveAt(last);
        wyrmDrawer=seat;wyrmTarget=-1;wyrmCardRollNumber=wyrmRollNumber;
        wyrmCardMovements=[];wyrmCardResult="";wyrmProtectionGained=false;
        wyrmCardPending=TargetsOpponent(wyrmCard.Effect);
        if(wyrmCardPending)
        {
            message+=$" Drew {wyrmCard.Title}. Choose an opponent.";
            return;
        }
        ResolveWyrmCard(seat,-1);
    }
    private void ResolveWyrmCard(int seat,int target)
    {
        var card=wyrmCard!;
        wyrmTarget=target;
        switch(card.Effect)
        {
            case WyrmAdventureEffect.Bravery:
                wyrmProtectionGained=!wyrmBravery[seat];
                wyrmBravery[seat]=true;
                wyrmCardResult=wyrmProtectionGained?$"Seat {seat+1} is protected from the next wyrm.":$"Seat {seat+1} is already protected.";
                break;
            case WyrmAdventureEffect.Advance:
            case WyrmAdventureEffect.Retreat:
                wyrmCardMovements=[MoveWyrm(seat,WyrmLandingAfter(seat,card.Effect==WyrmAdventureEffect.Advance?card.Steps:-card.Steps))];
                break;
            case WyrmAdventureEffect.NextWaygate:
                int next=Waygates.Keys.Where(n=>n>wyrmPositions[seat]).DefaultIfEmpty(-1).Min();
                wyrmCardMovements=[MoveWyrm(seat,next<0?WyrmLandingAfter(seat,2):next)];
                break;
            case WyrmAdventureEffect.PreviousWyrm:
                int previous=WyrmSlides.Keys.Where(n=>n<wyrmPositions[seat]).DefaultIfEmpty(-1).Max();
                wyrmCardMovements=[MoveWyrm(seat,previous<0?WyrmLandingAfter(seat,-2):previous)];
                break;
            case WyrmAdventureEffect.OpponentAdvance:
            case WyrmAdventureEffect.OpponentRetreat:
                wyrmCardMovements=[MoveWyrm(target,WyrmLandingAfter(target,card.Effect==WyrmAdventureEffect.OpponentAdvance?card.Steps:-card.Steps))];
                break;
            case WyrmAdventureEffect.Swap:
                int original=wyrmPositions[seat],other=wyrmPositions[target];
                wyrmCardMovements=[MoveWyrm(seat,other),MoveWyrm(target,original)];
                break;
        }
        if(wyrmCardMovements.Length>0)wyrmCardResult=string.Join(" ",wyrmCardMovements.Select(DescribeWyrmMove));
        DiscardWyrmCard();
        wyrmResolutionNumber++;
        message+=$" {card.Title}: {wyrmCardResult}";
        EndWyrmTurn();
    }
    // The authoritative roll is supplied by ApplyWyrms. Accepting a roll separately
    // also allows deterministic rule checks without changing the production RNG.
    internal bool RollWyrms(int seat,int roll)
    {
        if(finished||!Active(seat)||turn!=seat||wyrmCardPending||roll is <1 or >6)return false;
        wyrmRoll=roll;wyrmRider=seat;wyrmRollNumber++;wyrmHasRolled[seat]=true;
        var movement=MoveWyrm(seat,WyrmLandingAfter(seat,roll));
        wyrmStart=movement.Start;wyrmLanding=movement.Landing;wyrmEnd=movement.End;wyrmBraverySpent=movement.BraverySpent;
        message=$"Seat {seat+1} rolled {roll}. "+DescribeWyrmMove(movement);
        if(wyrmEnd<100&&roll is 3 or 6)DrawWyrmCard(seat);
        else EndWyrmTurn();
        return true;
    }
    private bool ApplyWyrms(int seat,BoardMove move,out string error)
    {
        error=wyrmCardPending?"Choose an active opponent to resolve the Adventure card.":"Wait for your turn or choose an adventurer before your first roll.";
        if(move.Kind=="concede")
        {
            if(wyrmCardPending&&seat==wyrmDrawer)
            {
                wyrmCardResult="The adventurer conceded.";DiscardWyrmCard();wyrmResolutionNumber++;
            }
            bool result=ClassicConcede(seat);
            if(finished&&wyrmCardPending){wyrmCardResult="The game ended.";DiscardWyrmCard();wyrmResolutionNumber++;}
            return result;
        }
        if(wyrmCardPending)
        {
            if(move.Kind!="wyrm-target"||turn!=seat||seat!=wyrmDrawer||!WyrmOpponents(seat).Contains(move.Value))return false;
            ResolveWyrmCard(seat,move.Value);return true;
        }
        if(move.Kind=="wyrm-token"&&!wyrmHasRolled[seat]&&move.Value is >=0 and <12){wyrmTokens[seat]=move.Value;return true;}
        if(move.Kind!="wyrm-roll"||turn!=seat)return false;
        if(!RollWyrms(seat,RandomNumberGenerator.GetInt32(1,7)))return false;
        RecordDiceRoll(seat,move,[wyrmRoll]);
        return true;
    }
    private BoardMove ChooseWyrmBot(ComputerSkill skill,Random random)
    {
        if(!wyrmCardPending)return new("wyrm-roll");
        var choices=WyrmOpponents(turn);
        if(skill==ComputerSkill.Beginner)return new("wyrm-target",choices[random.Next(choices.Length)]);
        int target=choices.MaxBy(s=>wyrmCard!.Effect switch
        {
            WyrmAdventureEffect.OpponentAdvance=>-PredictedWyrmEnd(s,WyrmLandingAfter(s,wyrmCard.Steps)),
            WyrmAdventureEffect.OpponentRetreat=>wyrmPositions[s]-PredictedWyrmEnd(s,WyrmLandingAfter(s,-wyrmCard.Steps))+wyrmPositions[s]*.1,
            _=>PredictedWyrmEnd(turn,wyrmPositions[s])-PredictedWyrmEnd(s,wyrmPositions[turn])
        });
        return new("wyrm-target",target);
    }
}
