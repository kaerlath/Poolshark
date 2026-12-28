using System.Numerics;
namespace Poolshark.Core;

public enum BowlingFormat { Singles2, Singles3, Singles4, Teams2, Teams4 }
public sealed record BowlingInput(float Board,float Target,float Hook,float Power,float Marker,bool? Reverse=null,BallType Ball=0,float Spin=1,BowlSkin Skin=BowlSkin.Sapphire)
{
    public bool Valid=>Math.Abs(Board)<=.49f&&Math.Abs(Target)<=.49f&&Math.Abs(Hook)<=1&&Power>=0&&Power<=1&&Marker>=0&&Marker<=1&&Spin is >=0 and <=1.5f&&Enum.IsDefined(Ball)&&Enum.IsDefined(Skin);
}
public sealed record BowlingReplay(long Number,int Seat,int Standing,ComputerBowl Shot,int Fallen,int DurationMs,int ElapsedMs);
public sealed record BowlingFrame(int Shooter,int Frame,int Standing,bool Complete,int? Winner,int[][][] Rolls,int?[][] Totals,BowlingReplay? Replay,int[] Scores,float? ReleaseCenter=null,
    byte[]? Wear=null,int TargetMask=0,string Announcement="",int Eliminated=0);

public sealed class BowlingMatch
{
    public static int Seats(BowlingFormat f)=>f switch {BowlingFormat.Singles3=>3,BowlingFormat.Singles4 or BowlingFormat.Teams2=>4,BowlingFormat.Teams4=>8,_=>2};
    public static bool Teams(BowlingFormat f)=>f is BowlingFormat.Teams2 or BowlingFormat.Teams4;
    public static bool Supports(BowlMode m,BowlingFormat f)=>Enum.IsDefined(m)&&m switch{
        BowlMode.Baker=>f==BowlingFormat.Teams2,BowlMode.Elimination=>!Teams(f),BowlMode.Drills=>false,_=>true};
    private readonly BowlingCard[] cards;
    private readonly BowlingFormat format;
    private readonly BowlMode mode;
    private readonly int count,first;
    private readonly byte[] wear=new byte[13];
    private readonly int[] streak,challenge;
    private readonly int[][] rounds;
    private int eliminated,round,played;
    private int? forfeit;
    public int DrillMask {get;set;}=1023;
    public string Announcement {get;private set;}="";
    public BowlingMatch(BowlingFormat format,int first=0,BowlMode mode=BowlMode.Standard,bool solo=false){
        if((!solo&&!Supports(mode,format))||(solo&&mode is BowlMode.Baker or BowlMode.Elimination))throw new ArgumentException("Incompatible bowling mode");
        this.format=format;this.mode=mode;count=solo?1:Seats(format);
        if(first<0||first>=count)throw new ArgumentOutOfRangeException(nameof(first));
        this.first=Shooter=first;
        cards=Enumerable.Range(0,mode==BowlMode.Baker?2:count).Select(_=>new BowlingCard()).ToArray();
        challenge=new int[count];streak=new int[cards.Length];
        rounds=Enumerable.Range(0,count).Select(_=>Enumerable.Repeat(-1,10).ToArray()).ToArray();
    }
    public int Shooter{get;private set;}
    private int Index=>mode==BowlMode.Baker?Shooter%2:Shooter;
    private bool Challenge=>mode is BowlMode.Precision or BowlMode.SpareChallenge or BowlMode.Elimination or BowlMode.Drills;
    public int Frame=>Challenge?round:cards[Index].Frame;
    private static readonly int[] Leaves=[1,64,512,6,18,36,26,52,72,576];
    private static readonly int[] Marks=[1,4,2,64,512,16,6,128,256,576];
    public int TargetMask=>mode==BowlMode.Precision?Marks[round%10]:0;
    public int Standing=>mode switch {BowlMode.SpareChallenge=>Leaves[round%10],BowlMode.Drills=>DrillMask,_=>Challenge?1023:cards[Index].Standing};
    public byte[] Wear=>[..wear];
    public void Track(BowlingRoll r){
        if(mode==BowlMode.Drills)return;
        // Accumulate traffic along the actual path, including cross-lane spare attempts.
        Span<float> changes=stackalloc float[13];changes.Clear();
        for(int i=1;i<r.Frames.Length;i++){
            var point=r.Frames[i].Ball;
            if(point.Y>14||Math.Abs(point.X)>.527f)break;
            int k=Math.Clamp((int)Math.Round((point.X/1.054f+.5f)*12),0,12);
            changes[k]+=Math.Max(0,point.Y-r.Frames[i-1].Ball.Y)*.52f;
        }
        for(int i=0;i<13;i++)wear[i]=(byte)Math.Min(255,wear[i]+(int)Math.Round(changes[i]));
    }
    public bool Complete=>forfeit!=null||(Challenge?mode!=BowlMode.Drills&&(round>=10||mode==BowlMode.Elimination&&BitOperations.PopCount((uint)eliminated)==count-1):cards.All(c=>c.Complete));
    public bool Forfeit(int seat){
        if(Complete||count!=2||seat is <0 or >1)return false;
        forfeit=1-seat;return true;
    }
    public int[] Scores{
        get{
            int[] raw=Challenge?[..challenge]:cards.Select(Total).ToArray();
            return Teams(format)&&mode!=BowlMode.Baker?Enumerable.Range(0,2).Select(side=>raw.Where((_,i)=>i%2==side).Sum()).ToArray():raw;
        }
    }
    private static int Total(BowlingCard c){
        for(int f=9;f>=0;f--)if(c.TotalThrough(f) is int value)return value;
        return 0;
    }
    public int? Winner{
        get{
            if(forfeit!=null)return forfeit;
            if(!Complete)return null;
            var scores=Scores;
            var contenders=Enumerable.Range(0,scores.Length).Where(i=>(eliminated&(1<<i))==0).ToArray();
            var leaders=contenders.Where(i=>scores[i]==contenders.Max(j=>scores[j])).ToArray();
            return leaders.Length==1?leaders[0]:null;
        }
    }
    public static string MarksFor(IReadOnlyList<int> r)=>string.Concat(r.Select((n,i)=>
        i>0&&r[i-1]!=10&&r[i-1]+n==10&&(i==1||r[0]==10)?"/":n==10?"X":n==0?"–":n.ToString()));
    private static bool Split(int mask){
        if((mask&1)!=0)return false;
        for(int i=1;i<10;i++)for(int j=i+1;j<10;j++)
            if((mask&(1<<i))!=0&&(mask&(1<<j))!=0){
                var a=BowlingLane.Pin(i);var b=BowlingLane.Pin(j);
                if(Math.Abs(a.Y-b.Y)<.01f){
                    if(j==i+1){
                        for(int k=0;k<i;k++)if((mask&(1<<k))==0&&Vector2.Distance(BowlingLane.Pin(k),(a+b)/2-new Vector2(0,.264f))<.01f)return true;
                    }
                    for(int k=i+1;k<j;k++)if((mask&(1<<k))==0)return true;
                }
            }
        return false;
    }
    public void Roll(int fallen){
        if(Complete||(fallen&~Standing)!=0)throw new ArgumentException("Invalid pinfall");
        int pins=BitOperations.PopCount((uint)fallen);
        if(Challenge){
            int points=mode switch{
                BowlMode.SpareChallenge=>fallen==Standing?10:0,
                BowlMode.Precision=>10*BitOperations.PopCount((uint)(fallen&TargetMask))-2*BitOperations.PopCount((uint)(fallen&~TargetMask)),
                _=>pins};
            Announcement=mode switch{
                BowlMode.Drills=>$"{pins} DOWN  /  REPEAT",
                BowlMode.SpareChallenge=>points==10?"SPARE!":"MISSED",
                _=>$"{points} POINTS"};
            if(mode==BowlMode.Drills)return;
            rounds[Shooter][round]=points;challenge[Shooter]+=points;
            played|=1<<Shooter;
            if((played|eliminated)==(1<<count)-1){
                if(mode==BowlMode.Elimination){
                    var group=Enumerable.Range(0,count).Where(i=>(eliminated&(1<<i))==0).ToArray();
                    var low=group.Where(i=>rounds[i][round]==group.Min(j=>rounds[j][round])).ToArray();
                    if(low.Length==1){eliminated|=1<<low[0];Announcement=$"P{low[0]+1} ELIMINATED";}
                    else Announcement="TIED LOW  /  ALL ADVANCE";
                }
                played=0;round++;
            }
            if(!Complete)do{Shooter=(Shooter+1)%count;}while((eliminated&(1<<Shooter))!=0);
            return;
        }
        int index=Index;
        var card=cards[index];int frame=card.Frame;
        bool fresh=card.Rolls(frame).Count==0||frame==9&&card.Standing==1023&&
            (card.Rolls(frame)[^1]==10||card.Rolls(frame).Count==2&&card.Rolls(frame).Sum()==10);
        bool noTap=mode==BowlMode.NoTap&&fresh&&pins==9;
        if(noTap)fallen=1023;
        card.Roll(fallen);
        bool strike=fresh&&fallen==1023;
        streak[index]=strike?streak[index]+1:0;
        Announcement=card.TotalThrough(9)==300?"PERFECT GAME!":noTap?"NO-TAP STRIKE!":strike?streak[index] switch{
            1=>"STRIKE!",2=>"DOUBLE!",3=>"TURKEY!",_=>$"{streak[index]} IN A ROW!"}:
            MarksFor(card.Rolls(frame)).EndsWith("/")?"SPARE!":fresh&&Split(card.Standing)?"SPLIT!":$"{pins} DOWN";
        if(card.Frame==frame||Complete)return;
        if(mode==BowlMode.Baker){Shooter=(first+cards.Sum(c=>c.Frame))%4;return;}
        do{Shooter=(Shooter+1)%count;}while(cards[Shooter].Complete);
    }
    public BowlingFrame Snapshot(BowlingReplay? replay)=>new(Shooter,Frame,Standing,Complete,Winner,
        Challenge?rounds.Select(r=>r.Select(n=>new[]{n}).ToArray()).ToArray():cards.Select(c=>Enumerable.Range(0,10).Select(f=>c.Rolls(f).ToArray()).ToArray()).ToArray(),
        Challenge?rounds.Select((r,i)=>r.Select((n,j)=>j<round||j==round&&(played&(1<<i))!=0?(int?)r.Take(j+1).Where((_,k)=>k==j||mode!=BowlMode.Elimination||r[k]>=0).Sum():null).ToArray()).ToArray():cards.Select(c=>Enumerable.Range(0,10).Select(c.TotalThrough).ToArray()).ToArray(),replay,Scores,Wear:Wear,TargetMask:TargetMask,Announcement:Announcement,Eliminated:eliminated);
}
