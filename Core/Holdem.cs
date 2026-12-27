using System.Security.Cryptography;

namespace Poolshark.Core;

public enum PokerStreet { Preflop, Flop, Turn, River, Complete, Exchange, FinalBet, Fourth, Fifth, Sixth, Seventh, Second, Third }
public enum PokerMove { Fold, Check, Call, RaiseTo, Exchange }
public sealed record PokerSeatView(string Name,int Stack,int Bet,bool InHand,bool Folded,int[]? Revealed,bool Bot=false);
public sealed record PokerView(long Hand,int Button,int Actor,PokerStreet Street,int Pot,int[] Board,PokerSeatView?[] Seats,
    int[]? Hole,int ToCall,int MinRaiseTo,int MaxRaiseTo,string Result,int BigBlind=20,int? ActionMs=null,PokerGame Variant=PokerGame.Holdem)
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
    public static string Describe(int score)
    {
        string[] ranks=["","","Two","Three","Four","Five","Six","Seven","Eight","Nine","Ten","Jack","Queen","King","Ace"];
        string Plural(int r)=>r==6?"Sixes":ranks[r]+"s";
        int a=(score>>16)&15,b=(score>>12)&15;
        string high=ranks[a];
        string article=a is 8 or 14?"an":"a";
        return (score>>20) switch {
            8 when a==14=>"a royal flush",
            8=>$"{article} {high}-high straight flush",
            7=>$"four {Plural(a)}",
            6=>$"a full house, {Plural(a)} over {Plural(b)}",
            5=>$"{article} {high}-high flush",
            4=>$"{article} {high}-high straight",
            3=>$"three {Plural(a)}",
            2=>$"two pair, {Plural(a)} and {Plural(b)}",
            1=>$"a pair of {Plural(a)}",
            _=>$"{high} high"
        };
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
public sealed class Holdem(PokerGame variant=PokerGame.Holdem)
{
    public PokerGame Variant=>variant;
    private bool Stud=>variant is PokerGame.FiveStud or PokerGame.SevenStud;
    private int Hidden=>variant==PokerGame.SevenStud?2:1;
    private int[] Visible(int[] cards)=>cards.Select((c,i)=>i<Hidden||i==6?-1:c).ToArray();
    private long Showing(int i)
    {
        long rank=0;
        foreach(var group in Visible(seats[i]!.Hole!).Where(c=>c>=0).GroupBy(c=>c%13).OrderByDescending(g=>g.Count()).ThenByDescending(g=>g.Key))
            rank=(rank<<7)+group.Count()*16+group.Key;
        return rank<<(7*(4-Visible(seats[i]!.Hole!).Where(c=>c>=0).Select(c=>c%13).Distinct().Count()));
    }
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
        if(i<0||i>=variant.Limit()||seats[i] is not null||stack is <1 or >1000000||string.IsNullOrWhiteSpace(name))return false;
        seats[i]=new(name,stack);return true;
    }
    public bool Open(int i)=>i>=0&&i<variant.Limit()&&seats[i] is null;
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
        else if(Actor==i&&(s.Folded||Street==PokerStreet.Exchange)){if(Street==PokerStreet.Exchange)s.Acted=0;Advance(i);}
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
        deck=fixedDeck?.ToArray()??CardDeck.Shuffle();
        int initial=variant==PokerGame.Draw?5:Stud?Hidden+1:2;
        ++Hand;pos=0;board.Clear();revealed=false;Result="";
        for(int i=0;i<10;i++)if(seats[i] is { } s){s.Hole=s.Stack>0&&(eligible?.Contains(i)??true)?new int[initial]:null;s.Bet=s.Committed=0;s.Acted=-1;s.Folded=false;}
        Button=Next(Button,i=>seats[i]?.Hole is not null);
        var order=Live().OrderBy(i=>(i-Button+9)%10).ToArray();
        for(int c=0;c<initial;c++)foreach(int i in order)seats[i]!.Hole![c]=deck[pos++];
        if(Stud)
        {
            blind=raise=bigBlind;
            Street=Hidden==1?PokerStreet.Second:PokerStreet.Third;
            foreach(int i in order){Pay(seats[i]!,Math.Max(1,blind/10));seats[i]!.Bet=0;}
            var funded=order.Where(i=>seats[i]!.Stack>0).ToArray();
            price=0;
            int low=Button;
            if(funded.Length>1){
                low=funded.MinBy(i=>{int c=seats[i]!.Hole![Hidden];return c%13*4+c/13;});
                Pay(seats[low]!,blind/2);
                price=seats[low]!.Bet;
            }
            Advance(low);return true;
        }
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
        if(Street==PokerStreet.Exchange){
            if(move!=PokerMove.Exchange||target is <0 or >31||System.Numerics.BitOperations.PopCount((uint)target)>3)return false;
            for(int c=0;c<5;c++)if((target&(1<<c))!=0)s.Hole![c]=deck[pos++];
            s.Acted=0;Advance(i);return true;
        }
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
            if(Street==PokerStreet.Exchange){
                Actor=Next(from,i=>live.Contains(i)&&seats[i]!.Acted<0&&!seats[i]!.Leaving);
                if(Actor>=0)return;
                Street=PokerStreet.FinalBet;
                foreach(int i in live)seats[i]!.Acted=-1;
                from=Button;continue;
            }
            Actor=Next(from,i=>funded.Contains(i)&&(funded.Length==1?
                seats[i]!.Bet<Math.Min(price,live.Where(j=>j!=i).Max(j=>seats[j]!.Bet)):
                seats[i]!.Acted<0||seats[i]!.Bet<price));
            if(Actor>=0)return;
            if(Street is PokerStreet.River or PokerStreet.FinalBet or PokerStreet.Seventh||
                variant==PokerGame.FiveStud&&Street==PokerStreet.Fifth){Finish(true);return;}
            if(variant!=PokerGame.Holdem){
                foreach(int i in live){seats[i]!.Bet=0;seats[i]!.Acted=-1;}
                price=0;raise=blind;from=Button;
                if(!Stud){Street=PokerStreet.Exchange;continue;}
                Street=Street switch{PokerStreet.Second=>PokerStreet.Third,PokerStreet.Third=>PokerStreet.Fourth,
                    PokerStreet.Fourth=>PokerStreet.Fifth,PokerStreet.Fifth=>PokerStreet.Sixth,_=>PokerStreet.Seventh};
                if(deck.Length-pos<live.Length)board.Add(deck[pos++]);
                else foreach(int i in live.OrderBy(i=>(i-Button+9)%10))seats[i]!.Hole=[..seats[i]!.Hole!,deck[pos++]];
                if(funded.Length>0)from=funded.OrderBy(i=>(i-Button+9)%10).MaxBy(Showing)-1;
                continue;
            }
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
        Result=string.Join(" · ",Enumerable.Range(0,10).Where(i=>payout[i]>0).Select(i=>{
            string name=seats[i]!.Name;
            string award=$"{name} {(name=="You"?"win":"wins")} {payout[i]}";
            if(variant==PokerGame.Holdem)return award;
            return ranks is null?award+" uncontested.":award+" with "+PokerRank.Describe(ranks[i])+".";
        }));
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
                revealed&&!p.Folded?p.Hole?.ToArray():Stud&&p.Hole!=null&&!p.Folded?Visible(p.Hole):null)).ToArray(),
            viewer is >=0 and <10?seats[viewer]?.Hole?.ToArray():null,
            acting?Math.Min(price-s!.Bet,s.Stack):0,acting?price+raise:0,
            acting&&CanRaise(s!)&&s!.Stack+s.Bet>price?s.Stack+s.Bet:0,Result,Math.Max(20,blind),Variant:variant);
    }
}

