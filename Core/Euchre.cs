namespace Poolshark.Core;

public sealed record EuchreView(int Dealer,int UpCard,int Trump=-1,int Maker=-1,bool Alone=false)
{
    public int SittingOut=>Alone?(Maker+2)%4:-1;
}
public sealed partial class BoardGame
{
    private bool IsEuchre=>kind==BoardGameKind.Euchre;
    private EuchreView euchre=new(-1,-1);
    private void DealEuchre()
    {
        stock=new(stock.Where(c=>c%13>=7));
        foreach(var h in hands){
            h.Clear();
            for(int j=0;j<5;j++)h.Add(stock.Dequeue());
            h.Sort();
        }
        euchre=new((turn+3)%4,stock.Dequeue());
        trickPhase=TrickPhase.Order;
        message="Order up the exposed suit or pass.";
    }
    public static int EuchreSuit(int card,int trump)=>
        trump>=0&&card%13==9&&card/13==3-trump?trump:card/13;
    public static int EuchreRank(int card,int trump,int lead)
    {
        int suit=EuchreSuit(card,trump);
        if(suit!=trump)return suit==lead?card%13:-1;
        return card%13==9?(card/13==trump?31:30):13+card%13;
    }
    public static int[] EuchreLegal(List<int> hand,List<int> pile,int trump)
    {
        if(pile.Count>0){
            int lead=EuchreSuit(pile[0],trump);
            var follow=hand.Where(c=>EuchreSuit(c,trump)==lead).ToArray();
            if(follow.Length>0)return follow;
        }
        return [..hand];
    }
    private int NextEuchreSeat(int seat)
    {
        int next=(seat+1)%4;
        return next==euchre.SittingOut?(next+1)%4:next;
    }
    private void StartEuchrePlay()
    {
        turn=NextEuchreSeat(euchre.Dealer);
        trickPhase=TrickPhase.Play;
        message="Follow suit. Both bowers count as trump.";
    }
    private void NextEuchreDeal()
    {
        roundNumber++;stock=new(CardDeck.Shuffle());DealTricks();
    }
    private int EuchreTop()
    {
        int lead=EuchreSuit(centerCards[0],euchre.Trump);
        return Enumerable.Range(0,centerCards.Count).MaxBy(i=>EuchreRank(centerCards[i],euchre.Trump,lead));
    }
    private bool Stick=>turn==euchre.Dealer&&trickPhase==TrickPhase.Name&&trickRules.HasFlag(TrickRules.StickDealer);
    private bool EuchreMove(BoardMove m)
    {
        var e=euchre;
        int up=e.UpCard/13;
        switch(trickPhase){
            case TrickPhase.Order:
            case TrickPhase.Name:
                bool first=trickPhase==TrickPhase.Order;
                if(m.Kind=="pass"){
                    if(Stick)return false;
                    if(turn!=e.Dealer){turn=(turn+1)%4;message="Passed.";}
                    else if(first){turn=(turn+1)%4;trickPhase=TrickPhase.Name;message="Choose another suit or pass.";}
                    else NextEuchreDeal();
                    return true;
                }
                if(first?m.Kind!="order":m.Kind!="name"||m.Value is <0 or >3||m.Value==up)return false;
                euchre=e with {Trump=first?up:m.Value,Maker=turn,Alone=m.Alone};
                if(first){
                    turn=e.Dealer;hands[turn].Add(e.UpCard);
                    trickPhase=TrickPhase.Discard;message="Dealer must discard one card privately.";
                }else StartEuchrePlay();
                return true;
            case TrickPhase.Discard:
                if(m.Kind!="discard"||!hands[turn].Remove(m.Value))return false;
                hands[turn].Sort();StartEuchrePlay();return true;
            case TrickPhase.Review:
                if(m.Kind!="next")return false;
                NextEuchreDeal();return true;
            case TrickPhase.Play:
                if(m.Kind!="play"||!LegalTrickCards().Contains(m.Value))return false;
                hands[turn].Remove(m.Value);centerCards.Add(m.Value);owners.Add(turn);
                if(centerCards.Count<(e.Alone?3:4)){turn=NextEuchreSeat(turn);return true;}
                turn=lastTaker=owners[EuchreTop()];taken[turn]++;
                lastCards=[..centerCards];lastOwners=[..owners];centerCards.Clear();owners.Clear();
                message=$"Seat {turn+1} took trick {taken.Sum()}.";
                if(taken.Sum()==5){
                    int team=e.Maker%2,won=taken[team]+taken[team+2];
                    int award=EuchrePoints(won,e.Alone);
                    if(won<3)team=1-team;
                    delta[team]=delta[team+2]=award;
                    scores[team]+=award;scores[team+2]+=award;
                    settled=true;finished=scores[team]>=TrickGoal;trickPhase=TrickPhase.Review;
                    message=(won<3?"Euchred! ":won==5?"Sweep! ":"")+$"Team {team+1} earns {award}.";
                }
                return true;
            default:return false;
        }
    }
    public static int EuchrePoints(int tricks,bool alone)=>tricks<3?2:tricks==5?(alone?4:2):1;
    private BoardMove EuchreBot(ComputerSkill skill,Random rng)
    {
        if(settled)return new("next");
        var e=euchre;var hand=hands[turn];
        bool beginner=skill==ComputerSkill.Beginner,advanced=skill==ComputerSkill.Advanced;
        int Value(int c,int s)=>EuchreSuit(c,s)==s?EuchreRank(c,s,s)-15:c%13==12?6:c%13-11;
        if(trickPhase is TrickPhase.Order or TrickPhase.Name){
            bool order=trickPhase==TrickPhase.Order;
            int Strength(int suit){
                int total=hand.Sum(c=>Value(c,suit));
                if(order&&turn==e.Dealer)total+=Math.Max(0,Value(e.UpCard,suit)-hand.Min(c=>Value(c,suit)));
                else if(order&&advanced)total+=(turn%2==e.Dealer%2?1:-1)*Value(e.UpCard,suit)/3;
                return total;
            }
            int best=order?e.UpCard/13:Enumerable.Range(0,4).Where(s=>s!=e.UpCard/13).MaxBy(Strength);
            int strength=Strength(best);
            if(!Stick&&strength<(beginner?rng.Next(10,29):advanced?18:16))return new("pass");
            return new(order?"order":"name",best,Alone:!beginner&&strength>=38);
        }
        int trump=e.Trump;
        if(trickPhase==TrickPhase.Discard)return new("discard",hand.MinBy(c=>Value(c,trump)));
        var legal=LegalTrickCards();
        if(beginner)return new("play",legal[rng.Next(legal.Length)]);
        int Cost(int c)=>EuchreRank(c,trump,EuchreSuit(c,trump));
        int choice=legal.MinBy(Cost);
        if(centerCards.Count==0){
            var aces=legal.Where(c=>c%13==12&&c/13!=trump).ToArray();
            choice=advanced&&turn%2!=e.Maker%2&&aces.Length>0?aces[0]:legal.MaxBy(Cost);
        }else{
            int top=EuchreTop(),lead=EuchreSuit(centerCards[0],trump);
            int Rank(int c)=>EuchreRank(c,trump,lead);
            if(owners[top]%2!=turn%2){
                var winning=legal.Where(c=>Rank(c)>Rank(centerCards[top])).ToArray();
                if(winning.Length>0)choice=advanced&&centerCards.Count==1&&Rank(winning.MaxBy(Rank))<=12?winning.MaxBy(Rank):winning.MinBy(Rank);
            }
        }
        return new("play",choice);
    }
}
