using System.Security.Cryptography;

namespace Poolshark.Core;

public enum PokerStreet { Preflop, Flop, Turn, River, Complete }
public enum PokerMove { Fold, Check, Call, RaiseTo }
public sealed record PokerSeatView(string Name,int Stack,int Bet,bool InHand,bool Folded,int[]? Revealed,bool Bot=false);
public sealed record PokerView(long Hand,int Button,int Actor,PokerStreet Street,int Pot,int[] Board,PokerSeatView?[] Seats,
    int[]? Hole,int ToCall,int MinRaiseTo,int MaxRaiseTo,string Result,int BigBlind=20,int? ActionMs=null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public long ReceivedAt { get; init; }
}
public static class PokerRank
{
    public static int Best(IReadOnlyList<int> cards)
    {
        int best=0;
        Span<int> five=stackalloc int[5];
        for(int a=0;a<cards.Count-4;a++) for(int b=a+1;b<cards.Count-3;b++)
        for(int c=b+1;c<cards.Count-2;c++) for(int d=c+1;d<cards.Count-1;d++) for(int e=d+1;e<cards.Count;e++)
        {
            five[0]=cards[a];five[1]=cards[b];five[2]=cards[c];five[3]=cards[d];five[4]=cards[e];
            best=Math.Max(best,Five(five));
        }
        return best;
    }
    private static int Five(ReadOnlySpan<int> cards)
    {
        Span<int> count=stackalloc int[15]; count.Clear();
        bool flush=true; int mask=0;
        foreach(int c in cards)
        {
            int rank=c%13+2; count[rank]++; mask|=1<<rank; flush &= c/13==cards[0]/13;
        }
        if(count[14]>0) mask|=2;
        int straight=0;
        for(int high=14;high>=5;high--) if(((mask>>(high-4))&31)==31) {straight=high;break;}
        int quad=0,trips=0,pair=0,second=0;
        Span<int> singles=stackalloc int[5]; singles.Clear();int n=0;
        for(int i=14;i>=2;i--)
        {
            switch(count[i])
            {
                case 4:quad=i;break;
                case 3:trips=i;break;
                case 2:if(pair==0)pair=i;else second=i;break;
                case 1:singles[n++]=i;break;
            }
        }
        static int Pack(int kind,int a,int b=0,int c=0,int d=0,int e=0)=>(kind<<20)|(a<<16)|(b<<12)|(c<<8)|(d<<4)|e;
        if(flush&&straight>0)return Pack(8,straight);
        if(quad>0)return Pack(7,quad,singles[0]);
        if(trips>0&&pair>0)return Pack(6,trips,pair);
        if(flush)return Pack(5,singles[0],singles[1],singles[2],singles[3],singles[4]);
        if(straight>0)return Pack(4,straight);
        if(trips>0)return Pack(3,trips,singles[0],singles[1]);
        if(second>0)return Pack(2,pair,second,singles[0]);
        if(pair>0)return Pack(1,pair,singles[0],singles[1],singles[2]);
        return Pack(0,singles[0],singles[1],singles[2],singles[3],singles[4]);
    }
}
public sealed class Holdem
{
    private sealed class Seat(string name,int stack)
    {
        internal string Name=name; internal int Stack=stack, Bet, Committed, Acted=-1;
        internal bool Folded, Leaving; internal int[]? Hole;
    }
    private readonly Seat?[] seats=new Seat?[10];
    private readonly List<int> board=[];
    private int[] deck=[];
    private int pos, price, raise, blind;
    private bool revealed;
    public long Hand {get;private set;}
    public int Button {get;private set;}=-1;
    public int Actor {get;private set;}=-1;
    public PokerStreet Street {get;private set;}=PokerStreet.Complete;
    public string Result {get;private set;}="";
    public bool Sit(int i,string name,int stack)
    {
        if(i is <0 or >9||seats[i] is not null||stack is <1 or >1000000||string.IsNullOrWhiteSpace(name))return false;
        seats[i]=new(name,stack);return true;
    }
    public bool Open(int i)=>i is >=0 and <10&&seats[i] is null;
    public bool Refill(int i)
    {
        if(Street!=PokerStreet.Complete||i is <0 or >9||seats[i] is not {Stack:0,Leaving:false} s)return false;
        s.Stack=2000;return true;
    }
    public bool Leave(int i)
    {
        if(i is <0 or >9||seats[i] is not { } s)return false;
        if(Street==PokerStreet.Complete||s.Hole is null){seats[i]=null;return true;}
        s.Leaving=true;
        if(s.Stack>0)s.Folded=true;
        if(Live().Count()<=1) Finish(false);
        else if(Actor==i&&s.Folded) Advance(i);
        return true;
    }
    private IEnumerable<int> Live()=>Enumerable.Range(0,10).Where(i=>seats[i] is {Hole:not null,Folded:false});
    private int Next(int i,Func<int,bool> eligible)
    {
        for(int j=1;j<=10;j++)if(eligible((i+j+10)%10))return (i+j+10)%10;
        return -1;
    }
    public bool Deal(int bigBlind=20,IReadOnlyList<int>? fixedDeck=null,IReadOnlySet<int>? eligible=null)
    {
        if(Street!=PokerStreet.Complete||bigBlind is <2 or >100000||Enumerable.Range(0,10).Count(i=>(eligible?.Contains(i)??true)&&seats[i] is {Leaving:false,Stack:>0})<2)return false;
        if(fixedDeck is not null&&(fixedDeck.Count!=52||!fixedDeck.Order().SequenceEqual(Enumerable.Range(0,52))))return false;
        deck=fixedDeck?.ToArray()??Enumerable.Range(0,52).ToArray();
        if(fixedDeck is null)for(int i=51;i>0;i--){int j=RandomNumberGenerator.GetInt32(i+1);(deck[i],deck[j])=(deck[j],deck[i]);}
        ++Hand;pos=0;board.Clear();revealed=false;Result="";
        for(int i=0;i<10;i++)if(seats[i] is { } s){s.Hole=s.Stack>0&&(eligible?.Contains(i)??true)?new int[2]:null;s.Bet=s.Committed=0;s.Acted=-1;s.Folded=false;}
        Button=Next(Button,i=>seats[i]?.Hole is not null);
        var order=Live().OrderBy(i=>(i-Button+9)%10).ToArray();
        for(int c=0;c<2;c++)foreach(int i in order)seats[i]!.Hole![c]=deck[pos++];
        int small=order.Length==2?Button:order[0];
        int big=Next(small,i=>seats[i]?.Hole is not null);
        blind=bigBlind;raise=price=blind;Street=PokerStreet.Preflop;
        Pay(seats[small]!,blind/2);Pay(seats[big]!,blind);
        Advance(big);return true;
    }
    private static void Pay(Seat s,int amount)
    {amount=Math.Min(amount,s.Stack);s.Stack-=amount;s.Bet+=amount;s.Committed+=amount;}
    public bool Act(int i,PokerMove move,int target=0)
    {
        if(i<0||i!=Actor||Street==PokerStreet.Complete||seats[i] is not { } s)return false;
        int need=price-s.Bet;
        switch(move)
        {
            case PokerMove.Fold:s.Folded=true;break;
            case PokerMove.Check when need==0:break;
            case PokerMove.Call when need>0:Pay(s,need);break;
            case PokerMove.RaiseTo when CanRaise(s)&&target>price&&target<=s.Bet+s.Stack&&(target>=price+raise||target==s.Bet+s.Stack):
                Pay(s,target-s.Bet);if(target-price>=raise)raise=target-price;price=target;break;
            default:return false;
        }
        s.Acted=price;Advance(i);return true;
    }
    private bool CanRaise(Seat s)=>(s.Acted<0||price-s.Acted>=raise)&&Live().Count(i=>seats[i]!.Stack>0)>1;
    private void Advance(int from)
    {
        while(true)
        {
            var live=Live().ToArray();
            if(live.Length<=1){Finish(false);return;}
            var funded=live.Where(i=>seats[i]!.Stack>0).ToArray();
            Actor=Next(from,i=>funded.Contains(i)&&(funded.Length==1?
                seats[i]!.Bet<Math.Min(price,live.Where(j=>j!=i).Max(j=>seats[j]!.Bet)):
                seats[i]!.Acted<0||seats[i]!.Bet<price));
            if(Actor>=0)return;
            if(Street==PokerStreet.River){Finish(true);return;}
            ++pos;int draw=Street==PokerStreet.Preflop?3:1;
            for(int i=0;i<draw;i++)board.Add(deck[pos++]);
            Street++;price=0;raise=blind;from=Button;
            foreach(var s in seats)if(s is not null){s.Bet=0;s.Acted=-1;}
        }
    }
    private void Finish(bool showdown)
    {
        var live=Live().ToArray(); revealed=showdown;
        var ranks=showdown?live.ToDictionary(i=>i,i=>PokerRank.Best(board.Concat(seats[i]!.Hole!).ToArray())):null;
        int[] payout=new int[10];
        var invested=Enumerable.Range(0,10).Where(i=>seats[i] is {Committed:>0}).ToArray();
        int lower=0;
        foreach(int level in invested.Select(i=>seats[i]!.Committed).Distinct().Order())
        {
            var contributors=invested.Where(i=>seats[i]!.Committed>=level).ToArray();
            int amount=(level-lower)*contributors.Length;lower=level;
            if(contributors.Length==1){seats[contributors[0]]!.Stack+=amount;continue;}
            var eligible=contributors.Where(live.Contains).ToArray();
            if(eligible.Length==0)eligible=live;
            if(eligible.Length==0){foreach(int i in contributors)seats[i]!.Stack+=amount/contributors.Length;continue;}
            if(ranks is not null){int high=eligible.Max(i=>ranks[i]);eligible=eligible.Where(i=>ranks[i]==high).ToArray();}
            eligible=eligible.OrderBy(i=>(i-Button+9)%10).ToArray();
            for(int j=0;j<eligible.Length;j++)payout[eligible[j]]+=amount/eligible.Length+(j<amount%eligible.Length?1:0);
        }
        Result=string.Join(" · ",Enumerable.Range(0,10).Where(i=>payout[i]>0).Select(i=>$"{seats[i]!.Name} wins {payout[i]}"));
        for(int i=0;i<10;i++)if(seats[i] is { } s)
        {s.Stack+=payout[i];s.Bet=s.Committed=0;if(s.Leaving)seats[i]=null;}
        Actor=-1;Street=PokerStreet.Complete;
    }
    public PokerView View(int viewer)
    {
        var s=Actor>=0?seats[Actor]:null;
        bool acting=s is not null&&viewer==Actor;
        return new(Hand,Button,Actor,Street,seats.Sum(p=>p?.Committed??0),[..board],
            seats.Select(p=>p is null?null:new PokerSeatView(p.Name,p.Stack,p.Bet,p.Hole is not null,p.Folded,
                revealed&&!p.Folded?p.Hole?.ToArray():null)).ToArray(),
            viewer is >=0 and <10?seats[viewer]?.Hole?.ToArray():null,
            acting?Math.Min(price-s!.Bet,s.Stack):0,acting?price+raise:0,
            acting&&CanRaise(s!)&&s!.Stack+s.Bet>price?s.Stack+s.Bet:0,Result,Math.Max(20,blind));
    }
}

