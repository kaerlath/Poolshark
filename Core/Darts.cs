namespace Poolshark.Core;

public enum DartDistance { Short, Regulation, Long }
public enum DartRing { Miss, Single, Double, Treble, OuterBull, Bull }
public readonly record struct DartHit(int Number,DartRing Ring)
{
    public int Points=>Ring switch
    {
        DartRing.Single=>Number,DartRing.Double=>2*Number,DartRing.Treble=>3*Number,
        DartRing.OuterBull=>25,DartRing.Bull=>50,_=>0
    };
    public bool IsDouble=>Ring is DartRing.Double or DartRing.Bull;
    public string Label=>Ring switch
    {
        DartRing.Single=>$"{Number}",DartRing.Double=>$"D{Number}",DartRing.Treble=>$"T{Number}",
        DartRing.OuterBull=>"Outer bull",DartRing.Bull=>"Bull",_=>"Miss"
    };
}

public static class DartBoard
{
    // Coordinates are in outer scoring-ring radii, X right and Y down.
    private static readonly int[] Order=[20,1,18,4,13,6,10,15,2,17,3,19,7,16,8,11,14,9,12,5];
    public static IReadOnlyList<int> Clockwise { get; }=Array.AsReadOnly(Order);
    public const double Bull=6.35/170, OuterBull=15.9/170, TrebleIn=99.4/170, TrebleOut=107.4/170,
        DoubleIn=162.0/170, DoubleOut=1, Face=225.5/170;
    public const double Wedge=Math.PI/10;
    public static DartHit Score(V landing)
    {
        if(!double.IsFinite(landing.X)||!double.IsFinite(landing.Y)) return default;
        double r=landing.XY.Length;
        if(r>DoubleOut) return default;
        if(r<=Bull) return new(25,DartRing.Bull);
        if(r<=OuterBull) return new(25,DartRing.OuterBull);
        double angle=Math.Atan2(landing.X,-landing.Y);
        int index=(int)Math.Floor(angle/Wedge+.5);
        int n=Order[(index+20)%20];
        var ring=r>=DoubleIn?DartRing.Double:r>=TrebleIn&&r<=TrebleOut?DartRing.Treble:DartRing.Single;
        return new(n,ring);
    }
}

public readonly record struct DartSample(double Time,V Point);
public readonly record struct DartInput(V Aim,double Forward,double Lateral,double Seconds,double Sensitivity);
public readonly record struct DartThrow(V Aim,V Landing,double Pace,double Drift,DartDistance Distance,string Feedback)
{
    public DartHit Hit=>DartBoard.Score(Landing);
}

public static class DartFlick
{
    public const double IdealPace=4.4;
    private const double Window=.115;
    public static double Metres(DartDistance distance)=>distance switch
    {
        DartDistance.Short=>1.95,DartDistance.Long=>2.75,_=>2.37
    };
    public static bool TryRelease(V aim,IReadOnlyList<DartSample> motion,DartDistance distance,double sensitivity,ulong seed,out DartThrow dart)
    {
        dart=default;
        return TryMeasure(aim,motion,sensitivity,out var input)&&TryThrow(input,distance,seed,out dart);
    }
    public static bool TryMeasure(V aim,IReadOnlyList<DartSample> motion,double sensitivity,out DartInput input)
    {
        input=default;
        if(motion.Count<2||!double.IsFinite(aim.X)||!double.IsFinite(aim.Y)||
            !double.IsFinite(sensitivity)||sensitivity is <.5 or >2) return false;
        var last=motion[^1];
        if(!double.IsFinite(last.Time)||!double.IsFinite(last.Point.X)||!double.IsFinite(last.Point.Y)) return false;
        int first=motion.Count-2;
        while(first>0&&motion[first].Time>last.Time-Window) first--;
        var start=motion[first];
        if(start.Time<last.Time-Window&&first+1<motion.Count&&motion[first+1].Time>start.Time)
        {
            double t=Math.Clamp((last.Time-Window-start.Time)/(motion[first+1].Time-start.Time),0,1);
            start=new(start.Time+(motion[first+1].Time-start.Time)*t,start.Point+(motion[first+1].Point-start.Point)*t);
        }
        var delta=last.Point-start.Point;
        double elapsed=last.Time-start.Time;
        input=new(aim,-delta.Y,delta.X,elapsed,sensitivity);
        return Valid(input);
    }
    private static bool Valid(DartInput i)=>
        double.IsFinite(i.Aim.X)&&Math.Abs(i.Aim.X)<=1.5&&double.IsFinite(i.Aim.Y)&&Math.Abs(i.Aim.Y)<=1.5&&i.Aim.Z==0&&
        double.IsFinite(i.Forward)&&i.Forward is >=.07 and <=8&&double.IsFinite(i.Lateral)&&Math.Abs(i.Lateral)<=8&&
        double.IsFinite(i.Seconds)&&i.Seconds is >=.008 and <=.116&&double.IsFinite(i.Sensitivity)&&i.Sensitivity is >=.5 and <=2&&
        i.Forward/i.Seconds*i.Sensitivity>=1;
    public static bool TryThrow(DartInput input,DartDistance distance,ulong seed,out DartThrow dart)
    {
        dart=default;
        if(!Valid(input)||!Enum.IsDefined(distance)) return false;
        double pace=input.Forward/input.Seconds*input.Sensitivity;
        double drift=Math.Clamp(input.Lateral/input.Forward,-2,2);
        double paceError=(Math.Clamp(pace,1,11)-IdealPace)/IdealPace;
        double scale=distance switch { DartDistance.Short=>.73,DartDistance.Long=>1.35,_=>1 };
        // Timing affects both drop/lift and spread. Clean flicks still have a
        // small bounded spread, but aim dominates the outcome.
        double spread=(.009+.072*Math.Abs(paceError)+.035*Math.Abs(drift))*scale;
        double spoke=Next(ref seed)*2*Math.PI;
        double scatter=Math.Sqrt(Next(ref seed))*spread;
        var bias=new V(.105*drift,-.118*paceError)*scale;
        var landing=input.Aim+bias+new V(Math.Cos(spoke),Math.Sin(spoke))*scatter;
        string feedback=Math.Abs(drift)>.24?(drift>0?"Pulled right":"Pulled left"):
            paceError<-.23?"Soft release":paceError>.26?"Fast release":"Clean release";
        dart=new(input.Aim,landing,pace,drift,distance,feedback);
        return true;
    }
    private static double Next(ref ulong state)
    {
        unchecked
        {
            state+=0x9E3779B97F4A7C15UL;
            ulong z=state;
            z=(z^(z>>30))*0xBF58476D1CE4E5B9UL;
            z=(z^(z>>27))*0x94D049BB133111EBUL;
            return ((z^(z>>31))>>11)*(1d/(1UL<<53));
        }
    }
}

public enum DartVisitResult { InProgress, TurnEnded, Bust, Won }
public readonly record struct ScoredDart(DartHit Hit,int Shooter,DartVisitResult Result,int Remaining);
public sealed class DartLeg
{
    private readonly int[] remaining=new int[2];
    public int Shooter { get; private set; }
    public int DartsUsed { get; private set; }
    public int? Winner { get; private set; }
    public int VisitStart { get; private set; }
    public int Remaining(int seat)=>remaining[seat];

    public DartLeg(int start=501) => Reset(0,start);
    public void Reset(int starter=0,int start=501)
    {
        if(starter is not (0 or 1)||start is <2 or >501) throw new ArgumentOutOfRangeException();
        remaining[0]=remaining[1]=VisitStart=start;
        Shooter=starter; DartsUsed=0; Winner=null;
    }
    public ScoredDart? Throw(V landing)
    {
        if(Winner is not null||!double.IsFinite(landing.X)||!double.IsFinite(landing.Y)) return null;
        var hit=DartBoard.Score(landing);
        int player=Shooter;
        int next=remaining[player]-hit.Points;
        DartsUsed++;
        if(next<0||next==1||next==0&&!hit.IsDouble)
        {
            remaining[player]=VisitStart; NextVisit();
            return new(hit,player,DartVisitResult.Bust,remaining[player]);
        }
        remaining[player]=next;
        if(next==0)
        {
            Winner=player;
            return new(hit,player,DartVisitResult.Won,0);
        }
        if(DartsUsed==3)
        {
            NextVisit();
            return new(hit,player,DartVisitResult.TurnEnded,next);
        }
        return new(hit,player,DartVisitResult.InProgress,next);
    }
    public bool Forfeit(int player)
    {
        if(player is not (0 or 1)||Winner is not null) return false;
        Winner=1-player;
        return true;
    }
    private void NextVisit()
    {
        Shooter=1-Shooter;
        DartsUsed=0;
        VisitStart=remaining[Shooter];
    }
}
