using System.Numerics;

namespace Poolshark.Core;

// Standalone ten-pin rules and a fixed-step planar prototype, in metres and seconds.
public sealed class BowlingCard
{
    public const int FullRack=1023;
    private readonly List<int>[] frames=Enumerable.Range(0,10).Select(_=>new List<int>()).ToArray();
    public int Frame { get; private set; }
    public int Standing { get; private set; }=FullRack;
    public bool Complete=>Frame==10;
    public IReadOnlyList<int> Rolls(int frame)=>frames[frame];
    public void Roll(int fallen)
    {
        if(Complete || (fallen&~Standing)!=0) throw new ArgumentException("Invalid pinfall.");
        var f=frames[Frame];
        f.Add(BitOperations.PopCount((uint)fallen));
        Standing &= ~fallen;
        if(Frame<9)
        {
            if(f.Count==2||f[0]==10) { Frame++; Standing=FullRack; }
        }
        else if(f.Count==3 || (f.Count==2 && f[0]+f[1]<10)) Frame++;
        else if(Standing==0) Standing=FullRack;
    }

    public int? TotalThrough(int frame)
    {
        int total=0;
        for(int i=0;i<=frame;i++)
        {
            var f=frames[i];
            if(f.Count==0) return null;
            if(i==9) return Complete?total+f.Sum():null;
            bool strike=f[0]==10;
            if(!strike&&f.Count<2) return null;
            int bonus=strike?2:f.Sum()==10?1:0;
            var next=frames.Skip(i+1).SelectMany(r=>r).Take(bonus).ToArray();
            if(next.Length!=bonus) return null;
            total+=f.Sum()+next.Sum();
        }
        return total;
    }
}

public static class BowlingRelease
{
    public const float CleanHalfWidth=.045f;
    public const float MinimumCenter=.30f, MaximumCenter=.70f;
    public const double CrossingSeconds=.78;
    public static float NextCenter(float previous,Random random)
    {
        // Sample either side of the old zone, with a visible minimum shift.
        float left=Math.Max(0,previous-.055f-MinimumCenter);
        float right=Math.Max(0,MaximumCenter-previous-.055f);
        float pick=(float)random.NextDouble()*(left+right);
        return Math.Clamp(pick<left?MinimumCenter+pick:previous+.055f+(pick-left),MinimumCenter,MaximumCenter);
    }
    public static (float Marker,bool Reverse) Sweep(double elapsed)
    {
        double phase=Math.Max(0,elapsed)/CrossingSeconds%2;
        return phase<=1?((float)phase,false):((float)(2-phase),true);
    }
    public static (float Target,string Feedback) Resolve(float target,float marker,float center=.5f,bool reverse=false)
    {
        float error=(Math.Clamp(marker,0,1)-Math.Clamp(center,MinimumCenter,MaximumCenter))*(reverse?-1:1);
        float miss=MathF.CopySign(MathF.Max(0,MathF.Abs(error)-CleanHalfWidth),error);
        // A miss steers the release rather than changing physics after impact.
        return (Math.Clamp(target+miss*.31f,-.49f,.49f),
            miss==0?"Clean release":error<0?"Early · pulled left":"Late · pushed right");
    }
}
