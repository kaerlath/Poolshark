namespace Poolshark.Core;

public sealed record CardView(int[] Hand,int[] Counts,int[] Center,int[] Owners,int Round,int Remaining,bool Settled,int[]? FirstHand,int Wager,TrickView? Trick=null);
public sealed partial class BoardGame
{
    public static bool IsCardGame(BoardGameKind k)=>TrickGame(k)||k is BoardGameKind.Blackjack or BoardGameKind.War or BoardGameKind.GoFish;
    private List<int>[] hands=[];
    private readonly HashSet<int> hiddenWarCards=[]; private readonly List<int> centerCards=[], owners=[];
    private Queue<int> stock=new();
    private int roundNumber=1;
    private bool settled;
    private List<int>? split;
    private int wager=10;
    private int[] wagers=[];
    private List<int>?[] splits=[];
    private int[] splitBets=[];
    private int[] requests=[];
    private IEnumerable<int> Playing()=>Enumerable.Range(0,seats).Where(Active);
    private void InitCards()
    {
        hands=Enumerable.Range(0,seats).Select(_=>new List<int>()).ToArray();
        requests=Enumerable.Repeat(-1,seats).ToArray();
        stock=new(CardDeck.Shuffle());
        if(TrickGame(kind)){DealTricks();return;}
        if(kind==BoardGameKind.Blackjack){DealBlackjack();return;}
        if(kind==BoardGameKind.War){
            int count=52/seats;
            foreach(int i in Playing()){for(int j=0;j<count;j++)hands[i].Add(stock.Dequeue());scores[i]=count;}
            stock.Clear();return;
        }
        foreach(int i in Playing()){
            for(int j=0;j<(seats<=3?7:5);j++)hands[i].Add(stock.Dequeue());
            Books(i);
        }
        FishTurn(0);
    }
    private CardView CardsFor(int viewer)
    {
        bool own=Active(viewer)&&kind!=BoardGameKind.War;
        return new(own?hands[viewer].ToArray():[],hands.Select(h=>h.Count).ToArray(),
            kind==BoardGameKind.Blackjack&&!settled?[centerCards[0],-1]:centerCards.Select((c,i)=>hiddenWarCards.Contains(i)?-1:c).ToArray(),
            owners.ToArray(),roundNumber,stock.Count,settled,own&&viewer==turn?split?.ToArray():null,wager,TrickGame(kind)?TrickSnapshot(viewer):null);
    }
    private bool CardAction(int seat,BoardMove move)
    {
        if(finished||!Active(seat))return false;
        if(move.Kind=="concede"){
            conceded[seat]=true;
            if(TrickGame(kind)){finished=true;message=$"Seat {seat+1} conceded.";return true;}
            if(Playing().Count()<=1){finished=true;return true;}
            if(kind==BoardGameKind.GoFish){
                stock=new(stock.Concat(hands[seat]).OrderBy(_=>System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue)));
                hands[seat].Clear();FishTurn(turn);
            }else if(kind==BoardGameKind.War){hands[seat].Clear();scores[seat]=0;WarTurn(turn);}
            else if(seat==turn){if(settled)turn=Playing().First();else NextBlackjack();}
            return true;
        }
        if(seat!=turn)return false;
        if(TrickGame(kind))return PlayTrickMove(move);
        if(kind==BoardGameKind.GoFish)return Ask(move);
        if(kind==BoardGameKind.Blackjack)return Blackjack(move.Kind);
        if(move.Kind!="flip")return false;
        centerCards.Clear();owners.Clear();hiddenWarCards.Clear();
        var contenders=Playing().Where(i=>hands[i].Count>0).ToArray();
        int winner;
        while(true){
            var high=-1;var tied=new List<int>();
            foreach(int i in contenders){
                int card=hands[i][0];hands[i].RemoveAt(0);owners.Add(i);centerCards.Add(card);
                if(card%13>high){high=card%13;tied.Clear();}
                if(card%13==high)tied.Add(i);
            }
            if(tied.Count==1){winner=tied[0];break;}
            contenders=tied.Where(i=>hands[i].Count>0).ToArray();
            if(contenders.Length==0){
                for(int j=0;j<centerCards.Count;j++)hands[owners[j]].Add(centerCards[j]);
                message="Tied final battle.";finished=true;return true;
            }
            foreach(int i in contenders)for(int k=0;k<3&&hands[i].Count>1;k++){
                hiddenWarCards.Add(centerCards.Count);owners.Add(i);centerCards.Add(hands[i][0]);hands[i].RemoveAt(0);
            }
        }
        hands[winner].AddRange(centerCards);
        foreach(int i in Playing())scores[i]=hands[i].Count;
        message=$"Battle {roundNumber} · Seat {winner+1} takes {centerCards.Count} cards.";
        WarTurn(turn+1);
        if(roundNumber>=200)finished=true;
        if(!finished)roundNumber++;
        return true;
    }
    private void WarTurn(int start)
    {
        int[] live=Playing().Where(i=>hands[i].Count>0).ToArray();
        if(live.Length<=1){finished=true;return;}
        turn=live.MinBy(i=>(i-start+seats)%seats);
    }
    private void Books(int i)
    {
        foreach(int rank in hands[i].GroupBy(c=>c%13).Where(g=>g.Count()==4).Select(g=>g.Key).ToArray()){
            hands[i].RemoveAll(c=>c%13==rank);scores[i]++;
        }
    }
    private void FishTurn(int start)
    {
        foreach(int i in Playing().OrderBy(i=>(i-start+seats)%seats))
            if(hands[i].Count==0&&stock.TryDequeue(out int c))hands[i].Add(c);
        var live=Playing().Where(i=>hands[i].Count>0).ToArray();
        if(live.Length==0){finished=true;return;}
        if(live.Length==1){
            int i=live[0];hands[i].AddRange(stock);stock.Clear();Books(i);finished=true;return;
        }
        turn=live.MinBy(i=>(i-start+seats)%seats);
    }
    private bool Ask(BoardMove move)
    {
        int other=move.Color,rank=move.Value;
        if(move.Kind!="ask"||other==turn||!Active(other)||hands[other].Count==0||!hands[turn].Any(c=>c%13==rank))return false;
        requests[turn]=rank;
        int[] got=hands[other].Where(c=>c%13==rank).ToArray();
        hands[other].RemoveAll(c=>c%13==rank);
        if(requests[other]==rank)requests[other]=-1;
        hands[turn].AddRange(got);
        bool again=got.Length>0;
        if(!again&&stock.TryDequeue(out int c)){hands[turn].Add(c);again=c%13==rank;}
        message=$"Seat {turn+1} asked seat {other+1} for {RankLabel(rank)} · "+(got.Length>0?$"Received {got.Length}":again?"Lucky draw!":"Go fish!");
        Books(turn);FishTurn(turn+(again?0:1));return true;
    }
    public static string RankLabel(int rank)=>rank==8?"10":"23456789TJQKA"[rank].ToString();
    public static int Total21(IEnumerable<int> hand)
    {
        int n=0,aces=0;
        foreach(int c in hand){if(c%13==12){aces++;n++;}else n+=Math.Min(10,c%13+2);}
        return aces>0&&n<=11?n+10:n;
    }
    private void DealBlackjack()
    {
        stock=new(CardDeck.Shuffle(6));settled=false;split=null;wager=10;message="";
        splits=new List<int>?[seats];wagers=new int[seats];splitBets=new int[seats];
        centerCards.Clear();centerCards.Add(stock.Dequeue());centerCards.Add(stock.Dequeue());
        foreach(int i in Playing()){hands[i]=[stock.Dequeue(),stock.Dequeue()];wagers[i]=10;}
        turn=Playing().First();
        if(Total21(centerCards)==21)Settle21();
    }
    private bool Blackjack(string action)
    {
        if(settled){if(action!="next")return false;roundNumber++;DealBlackjack();return true;}
        var hand=hands[turn];
        if(action=="split"&&split==null&&hand.Count==2&&hand[0]%13==hand[1]%13){
            split=[hand[1],stock.Dequeue()];hand[1]=stock.Dequeue();return true;
        }
        if(action=="double"&&hand.Count==2&&Total21(hand)<21)wager=20;
        else if(action!="stand"&&(action!="hit"||Total21(hand)>=21))return false;
        if(action!="stand")hand.Add(stock.Dequeue());
        if(action=="hit"&&Total21(hand)<21)return true;
        if(split!=null&&splits[turn]==null){
            splits[turn]=hand;splitBets[turn]=wager;hands[turn]=split;split=hand;wager=10;return true;
        }
        wagers[turn]=wager;NextBlackjack();return true;
    }
    private void NextBlackjack()
    {
        split=null;wager=10;
        int next=Playing().FirstOrDefault(i=>i>turn,-1);
        if(next>=0)turn=next;else Settle21();
    }
    private void Settle21()
    {
        settled=true;turn=Playing().First();
        while(Total21(centerCards)<17)centerCards.Add(stock.Dequeue());
        int dealer=Total21(centerCards);
        int Pay21(List<int> h,int bet,bool natural){
            int total=Total21(h);
            bool bj=natural&&total==21&&h.Count==2;
            if(dealer==21&&centerCards.Count==2)return bj?0:-bet;
            return bj?15:total>21?-bet:dealer>21||total>dealer?bet:total==dealer?0:-bet;
        }
        var results=new List<string>();
        foreach(int i in Playing()){
            int delta=Pay21(hands[i],wagers[i],splits[i]==null);
            if(splits[i] is {} first)delta+=Pay21(first,splitBets[i],false);
            scores[i]+=delta;results.Add($"Seat {i+1} {delta:+0;-0;0}");
        }
        message=$"Dealer {dealer} · "+string.Join(" · ",results);
        finished=roundNumber==10;
    }
    private BoardMove CardBot(ComputerSkill skill,Random rng)
    {
        if(TrickGame(kind))return TrickBot(skill,rng);
        if(kind==BoardGameKind.War)return new("flip");
        if(kind==BoardGameKind.Blackjack){
            if(settled)return new("next");
            int total=Total21(hands[turn]);
            if(skill==ComputerSkill.Advanced&&hands[turn].Count==2&&total==11)return new("double");
            int stop=skill switch{ComputerSkill.Beginner=>rng.Next(13,20),ComputerSkill.Advanced when centerCards[0]%13<=4=>13,_=>17};
            return new(total<stop?"hit":"stand");
        }
        var options=Playing().Where(i=>i!=turn&&hands[i].Count>0)
            .SelectMany(i=>hands[turn].Select(c=>new BoardMove("ask",c%13,Color:i)));
        return options.MaxBy(m=>rng.NextDouble()+(skill==ComputerSkill.Beginner?0:hands[turn].Count(c=>c%13==m.Value))+
            (skill==ComputerSkill.Advanced&&requests[m.Color]==m.Value?5:0))!;
    }
}
