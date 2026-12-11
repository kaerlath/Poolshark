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

public readonly record struct BowlingPose(Vector2 Ball,Vector2[] Pins,float Speed);
public sealed record BowlingRoll(BowlingPose[] Frames,int Fallen,float ReleaseMph);
public static class BowlingLane
{
    public const float Width=1.054f, Deck=18.288f, Arrows=4.572f, End=19.65f, ReplayStep=1f/60;
    public static Vector2 Pin(int i)
    {
        int row=0;
        while(i>row) i-=++row;
        return new((i-row*.5f)*.305f,Deck+row*.264f);
    }

    public static BowlingRoll Throw(float board,float target,float hook,float power,int standing)
    {
        const float dt=1f/480, ballR=.108f, pinR=.080f;
        board=Math.Clamp(board,-.49f,.49f); target=Math.Clamp(target,-.49f,.49f);
        hook=Math.Clamp(hook,-1,1); power=Math.Clamp(power,0,1);
        float launch=4.5f+power*4.2f;
        var p=new Vector2[11]; var v=new Vector2[11]; var poses=new List<BowlingPose>();
        for(int i=0;i<10;i++) p[i+1]=Pin(i);
        p[0]=new(board,0); v[0]=Vector2.Normalize(new(target-board,Arrows))*launch;
        bool gutter=false; int fallen=0;
        bool Active(int i)=>i==0?!gutter&&p[0].Y<End:(standing&(1<<(i-1)))!=0;
        for(int step=0;step<480*9;step++)
        {
            if(step%8==0) poses.Add(new(p[0],p[1..],v[0].Length()));
            if(!gutter&&p[0].Y<End)
            {
                float grip=Math.Clamp((p[0].Y-8f)/7f,0,1);
                v[0].X+=hook*.95f*grip*dt;
                v[0]*=1-(.014f+.017f*grip)*dt;
                p[0]+=v[0]*dt;
                if(MathF.Abs(p[0].X)>Width/2)
                { gutter=true; p[0].X=MathF.CopySign(.61f,p[0].X); v[0].X=0; }
            }
            else if(gutter&&p[0].Y<End) p[0].Y+=MathF.Max(v[0].Y,1)*dt;
            for(int i=1;i<=10;i++)
            {
                if(!Active(i)) continue;
                p[i]+=v[i]*dt;
                var speed=v[i].Length();
                if(speed>0) v[i]*=MathF.Max(0,1-1.60f*dt/speed);
                if(MathF.Abs(p[i].X)>.69f)
                { p[i].X=MathF.CopySign(.69f,p[i].X); v[i].X*=-.55f; }
                if(p[i].Y>End) { p[i].Y=End; v[i].Y*=-.32f; }
            }
            for(int a=0;a<10;a++) for(int b=a+1;b<=10;b++)
            {
                if(!Active(a)||!Active(b)) continue;
                Vector2 delta=p[b]-p[a]; float d=delta.Length(), gap=(a==0?ballR:pinR)+pinR;
                if(d>=gap) continue;
                var n=d>.00001f?delta/d:Vector2.UnitY;
                float ia=a==0?1f/6.8f:1f/1.55f, ib=1f/1.55f;
                var correction=n*((gap-d)/(ia+ib));
                p[a]-=correction*ia; p[b]+=correction*ib;
                float closing=Vector2.Dot(v[a]-v[b],n);
                if(closing<=0) continue;
                var impulse=n*(1.43f*closing/(ia+ib));
                v[a]-=impulse*ia; v[b]+=impulse*ib;
            }
            for(int i=1;i<=10;i++)
                if(Active(i)&&Vector2.DistanceSquared(p[i],Pin(i-1))>.098f*.098f) fallen|=1<<(i-1);
            if(p[0].Y>=End && v.Skip(1).All(w=>w.LengthSquared()<.0064f)) break;
        }
        poses.Add(new(p[0],p[1..],v[0].Length()));
        return new(poses.ToArray(),fallen,launch*2.23694f);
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
