namespace Poolshark.Core;

public enum BowlingFormat { Singles2, Singles3, Singles4, Teams2, Teams4 }
public sealed record BowlingInput(float Board,float Target,float Hook,float Power,float Marker,bool? Reverse=null)
{
    public bool Valid=>Math.Abs(Board)<=.49f&&Math.Abs(Target)<=.49f&&Math.Abs(Hook)<=1&&Power>=0&&Power<=1&&Marker>=0&&Marker<=1;
}
public sealed record BowlingReplay(long Number,int Seat,int Standing,ComputerBowl Shot,int Fallen,int DurationMs,int ElapsedMs);
public sealed record BowlingFrame(int Shooter,int Frame,int Standing,bool Complete,int? Winner,int[][][] Rolls,int?[][] Totals,BowlingReplay? Replay,int[] Scores,float? ReleaseCenter=null);

public sealed class BowlingMatch(BowlingFormat format,int first=0)
{
    private readonly BowlingCard[] cards=Enumerable.Range(0,Seats(format)).Select(_=>new BowlingCard()).ToArray();
    public static int Seats(BowlingFormat f)=>f switch {BowlingFormat.Singles3=>3,BowlingFormat.Singles4 or BowlingFormat.Teams2=>4,BowlingFormat.Teams4=>8,_=>2};
    public static bool Teams(BowlingFormat f)=>f is BowlingFormat.Teams2 or BowlingFormat.Teams4;
    public int Shooter { get; private set; }=first;
    public int Standing=>cards[Shooter].Standing;
    public bool Complete=>forfeit is not null||cards.All(c=>c.Complete);
    private int? forfeit;
    public bool Forfeit(int seat)
    {
        if(Complete||cards.Length!=2||seat is <0 or >1) return false;
        forfeit=1-seat; return true;
    }
    public int[] Scores=>Teams(format)?Enumerable.Range(0,2).Select(side=>cards.Where((_,i)=>i%2==side).Sum(Total)).ToArray():cards.Select(Total).ToArray();
    private static int Total(BowlingCard c)
    {
        for(int f=9;f>=0;f--) if(c.TotalThrough(f) is int value) return value;
        return 0;
    }
    public int? Winner
    {
        get
        {
            if(forfeit is int winner) return winner;
            if(!Complete) return null;
            var scores=Scores;
            var leaders=Enumerable.Range(0,scores.Length).Where(i=>scores[i]==scores.Max()).ToArray();
            return leaders.Length==1?leaders[0]:null;
        }
    }
    public void Roll(int fallen)
    {
        if(Complete) throw new InvalidOperationException();
        var card=cards[Shooter]; int frame=card.Frame;
        card.Roll(fallen);
        if(card.Frame==frame||Complete) return;
        do { Shooter=(Shooter+1)%cards.Length; } while(cards[Shooter].Complete);
    }
    public BowlingFrame Snapshot(BowlingReplay? replay)=>new(Shooter,cards[Shooter].Frame,Standing,Complete,Winner,
        cards.Select(c=>Enumerable.Range(0,10).Select(f=>c.Rolls(f).ToArray()).ToArray()).ToArray(),
        cards.Select(c=>Enumerable.Range(0,10).Select(c.TotalThrough).ToArray()).ToArray(),replay,Scores);
}
