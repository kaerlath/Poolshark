namespace Poolshark.Core;

[Flags]
public enum TrickRules { Standard=0, Short=1, JackBonus=2, SubtractMoon=4, NoBags=8, NoNil=16, StickDealer=32 }
public enum TrickPhase { Pass, Bid, Play, Review, Order, Name, Discard }
public sealed record TrickView(TrickPhase Phase,TrickRules Rules,int Goal,int Direction,int[] Bids,int[] Taken,int[] Points,int[] Bags,
    bool Broken,int[] Legal,int[] LastCards,int[] LastOwners,int Winner,int[] Delta,EuchreView? Euchre=null);

public sealed partial class BoardGame
{
    public static bool TrickGame(BoardGameKind k)=>k is BoardGameKind.Hearts or BoardGameKind.Spades or BoardGameKind.Euchre;
    public static bool ValidTrickRules(BoardGameKind? k,TrickRules r)=>(r & ~(k switch {
        BoardGameKind.Hearts=>TrickRules.Short|TrickRules.JackBonus|TrickRules.SubtractMoon,
        BoardGameKind.Euchre=>TrickRules.Short|TrickRules.StickDealer,
        BoardGameKind.Spades=>TrickRules.Short|TrickRules.NoBags|TrickRules.NoNil,_=>TrickRules.Standard}))==0;
    private TrickRules trickRules;
    private TrickPhase trickPhase;
    private readonly int[] bids=new int[4], taken=new int[4], penalties=new int[4], bags=new int[2], delta=new int[4];
    private readonly int[][] passed=new int[4][];
    private readonly HashSet<int> playedCards=[];
    private int[] lastCards=[],lastOwners=[];
    private int lastTaker=-1,jackSeat=-1;
    private bool broken;
    private bool SpadeGame=>kind==BoardGameKind.Spades;
    private int PassOffset=>((roundNumber-1)%4) switch {0=>1,1=>3,2=>2,_=>0};
    private int TrickGoal=>(IsEuchre?10:SpadeGame?500:100)/(trickRules.HasFlag(TrickRules.Short)?2:1);
    private TrickView TrickSnapshot(int viewer)=>new(trickPhase,trickRules,TrickGoal,PassOffset,[..bids],[..taken],[..penalties],[..bags],broken,
        viewer==turn&&!finished&&trickPhase==TrickPhase.Play?LegalTrickCards():[],[..lastCards],[..lastOwners],lastTaker,[..delta],IsEuchre?euchre:null);
    private void DealTricks()
    {
        settled=broken=false;lastTaker=jackSeat=-1;lastCards=[];lastOwners=[];
        Array.Clear(delta);Array.Clear(taken);Array.Clear(penalties);Array.Clear(passed);Array.Fill(bids,-1);
        playedCards.Clear();centerCards.Clear();owners.Clear();
        turn=(roundNumber-1)%4;
        if(IsEuchre){DealEuchre();return;}
        foreach(var h in hands){h.Clear();for(int i=0;i<13;i++)h.Add(stock.Dequeue());h.Sort();}
        trickPhase=SpadeGame?TrickPhase.Bid:PassOffset==0?TrickPhase.Play:TrickPhase.Pass;
        if(trickPhase==TrickPhase.Play)turn=Array.FindIndex(hands,h=>h.Contains(0));
        message=SpadeGame?"Bid the tricks you expect to win.":PassOffset==0?"No pass this hand. Lead the two of clubs.":"Choose three cards to pass.";
    }
    private static int HeartCost(int c)=>c==49?13:c/13==2?1:0;
    private int[] LegalTrickCards()
    {
        var h=hands[turn];
        if(IsEuchre)return EuchreLegal(h,centerCards,euchre.Trump);
        if(centerCards.Count==0){
            if(!SpadeGame&&playedCards.Count==0)return [0];
            int restricted=SpadeGame?3:2;
            if(!broken&&h.Any(c=>c/13!=restricted))return h.Where(c=>c/13!=restricted).ToArray();
        }else{
            int suit=centerCards[0]/13;
            if(h.Any(c=>c/13==suit))return h.Where(c=>c/13==suit).ToArray();
            if(!SpadeGame&&playedCards.Count<4&&h.Any(c=>HeartCost(c)==0))return h.Where(c=>HeartCost(c)==0).ToArray();
        }
        return [..h];
    }
    private int TrickStrength(int c)=>SpadeGame&&c>=39?13+c%13:c/13==centerCards[0]/13?c%13:-1;
    private int TopIndex()=>Enumerable.Range(0,centerCards.Count).MaxBy(i=>TrickStrength(centerCards[i]));
    private bool PlayTrickMove(BoardMove m)
    {
        if(IsEuchre)return EuchreMove(m);
        int c=m.Value;
        switch(trickPhase){
            case TrickPhase.Pass:
                if(m.Kind!="pass-three"||m.Choices is not {Length:3} pick||pick.Distinct().Count()!=3||!pick.All(hands[turn].Contains))return false;
                passed[turn]=[..pick];turn=(turn+1)%4;
                if(passed.All(a=>a!=null)){
                    for(int i=0;i<4;i++)foreach(int card in passed[i]){
                        hands[i].Remove(card);hands[(i+PassOffset)%4].Add(card);
                    }
                    foreach(var h in hands)h.Sort();
                    turn=Array.FindIndex(hands,h=>h.Contains(0));trickPhase=TrickPhase.Play;
                    message="Cards passed. Lead the two of clubs.";
                }
                return true;
            case TrickPhase.Bid:
                if(m.Kind!="bid"||c is <0 or >13||c==0&&trickRules.HasFlag(TrickRules.NoNil))return false;
                bids[turn]=c;turn=(turn+1)%4;
                if(bids.All(x=>x>=0)){trickPhase=TrickPhase.Play;message="Bids locked. Follow suit whenever possible.";}
                return true;
            case TrickPhase.Review:
                if(m.Kind!="next")return false;
                roundNumber++;stock=new(CardDeck.Shuffle());DealTricks();return true;
            default:
                if(m.Kind!="play"||!LegalTrickCards().Contains(c))return false;
                hands[turn].Remove(c);playedCards.Add(c);centerCards.Add(c);owners.Add(turn);
                if(c/13==(SpadeGame?3:2))broken=true;
                if(centerCards.Count<4){turn=(turn+1)%4;return true;}
                lastTaker=turn=owners[TopIndex()];taken[turn]++;
                if(!SpadeGame){
                    penalties[turn]+=centerCards.Sum(HeartCost);
                    if(centerCards.Contains(22))jackSeat=turn;
                }
                lastCards=[..centerCards];lastOwners=[..owners];centerCards.Clear();owners.Clear();
                message=$"Seat {turn+1} took trick {taken.Sum()}.";
                if(playedCards.Count==52)ScoreTricks();
                return true;
        }
    }
    public static (int Score,int Bags) ContractScore(int bid,int tricks,int oldBags,bool noBags)
    {
        int extra=Math.Max(0,tricks-bid),total=noBags?0:oldBags+extra;
        return ((tricks<bid?-10*bid:10*bid+extra)-100*(total/10),total%10);
    }
    private void ScoreTricks()
    {
        if(SpadeGame){
            for(int team=0;team<2;team++){
                int[] pair=[team,team+2];
                int bid=pair.Sum(i=>bids[i]);
                var result=ContractScore(bid,pair.Sum(i=>bids[i]>0?taken[i]:0),bags[team],trickRules.HasFlag(TrickRules.NoBags));
                bags[team]=result.Bags;
                int change=result.Score+pair.Sum(i=>bids[i]!=0?0:taken[i]==0?100:-100);
                foreach(int i in pair){delta[i]=change;scores[i]+=change;}
            }
            finished=scores.Max()>=TrickGoal&&scores[0]!=scores[1];
        }else{
            int moon=Array.IndexOf(penalties,26);
            for(int i=0;i<4;i++){
                delta[i]=moon<0?penalties[i]:trickRules.HasFlag(TrickRules.SubtractMoon)?(i==moon?-26:0):(i==moon?0:26);
                if(jackSeat==i&&trickRules.HasFlag(TrickRules.JackBonus))delta[i]-=10;
                scores[i]+=delta[i];
            }
            finished=scores.Max()>=TrickGoal;
        }
        settled=true;trickPhase=TrickPhase.Review;
        message=!SpadeGame&&penalties.Contains(26)?$"Seat {Array.IndexOf(penalties,26)+1} shot the moon!":"Hand scored.";
    }
    private int[] TrickWinners(int[] active)
    {
        int quitter=Array.IndexOf(conceded,true);
        if((SpadeGame||IsEuchre)&&quitter>=0)return active.Where(i=>i%2!=quitter%2).ToArray();
        return active.Where(i=>scores[i]==(SpadeGame||IsEuchre?scores.Max():active.Min(j=>scores[j]))).ToArray();
    }
    private BoardMove TrickBot(ComputerSkill skill,Random rng)
    {
        if(IsEuchre)return EuchreBot(skill,rng);
        var hand=hands[turn];
        bool novice=skill==ComputerSkill.Beginner,expert=skill==ComputerSkill.Advanced;
        if(trickPhase==TrickPhase.Review)return new("next");
        if(trickPhase==TrickPhase.Pass){
            int Risk(int c)=>c%13+(c>=49?20:0)+(expert&&hand.Count(x=>x/13==c/13)<=2?5:0)
                -(c==22&&trickRules.HasFlag(TrickRules.JackBonus)?30:0);
            return new("pass-three",Choices:hand.OrderByDescending(c=>novice?rng.Next():Risk(c)).Take(3).ToArray());
        }
        if(trickPhase==TrickPhase.Bid){
            int trumps=hand.Count(c=>c>=39);
            double strength=hand.Sum(c=>(c%13) switch {
                _ when c%13==12=>.93,
                _ when c%13==11=>hand.Count(x=>x/13==c/13)>1?.63:.23,
                _ when c%13==10=>.23,
                _=>0.0
            })+.62*Math.Max(0,trumps-3);
            int estimate=(int)Math.Round(strength);
            if(expert){
                if(!trickRules.HasFlag(TrickRules.NoNil)&&estimate==0&&trumps<=2&&hand.Max()<48&&bids[(turn+2)%4]!=0)return new("bid",0);
                if(trumps>=3&&Enumerable.Range(0,3).Any(s=>hand.All(c=>c/13!=s)))estimate++;
            }
            int partnerBid=Math.Max(0,bids[(turn+2)%4]);
            if(novice)estimate=Math.Clamp(estimate+(rng.Next(4)==0?rng.Next(-1,2):0),1,4);
            return new("bid",Math.Clamp(estimate,1,Math.Max(1,7-partnerBid)));
        }
        var legal=LegalTrickCards();
        if(novice&&(!SpadeGame||rng.Next(3)==0))return new("play",legal[rng.Next(legal.Length)]);
        int partner=(turn+2)%4;
        int top=centerCards.Count==0?-1:TopIndex();
        bool Wins(int c)=>top<0||TrickStrength(c)>TrickStrength(centerCards[top]);
        int Value(int c){
            int rank=c%13;
            if(!SpadeGame){
                if(top<0)return -rank-(c>=49?25:0);
                if(!Wins(c))return 100+HeartCost(c)*10+rank-(c==22&&trickRules.HasFlag(TrickRules.JackBonus)?60:0);
                if(expert&&top>=0&&centerCards.Count==3&&centerCards.Sum(HeartCost)==0&&HeartCost(c)==0)return 140+rank;
                return -rank-HeartCost(c)*10;
            }
            bool friend=top>=0&&owners[top]==partner;
            bool avoid=bids[turn]==0||friend&&bids[partner]!=0||expert&&bids[partner]>0&&taken[turn]+taken[partner]>=bids[turn]+bids[partner];
            if(expert&&bids[partner]==0&&bids[turn]>0&&(friend||!owners.Contains(partner)))avoid=false;
            if(top<0)return avoid?-rank:rank+(expert&&rank==12?20:0);
            if(avoid)return Wins(c)?-100-rank:rank;
            return Wins(c)?100+(centerCards.Count==3?-rank:rank):-rank;
        }
        return new("play",legal.MaxBy(Value));
    }
}
