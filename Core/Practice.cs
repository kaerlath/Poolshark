using System.Numerics;
namespace Poolshark.Core;

// Local practice geometry. The cushion noses, not the outer wood, define 100 x 50 in.
public sealed partial class Practice
{
    public const double Width=2.54, Height=1.27, StepSeconds=1.0/480, Radius=.028575;
    public static readonly IReadOnlyList<V> Pockets = Array.AsReadOnly(new V[]
        {new(0,0),new(Width/2,0),new(Width,0),new(0,Height),new(Width/2,Height),new(Width,Height)});
    public (V Cue,V Object)? FirstBallContact { get; private set; }
    public V? FirstCushionContact { get; private set; }
    private readonly List<Ball> balls = new(16);
    public IReadOnlyList<Ball> Balls { get; }
    private readonly List<int> sunk=new();
    public IReadOnlyList<int> Sunk { get; }
    private readonly List<ShotEvent> events = new();
    public IReadOnlyList<ShotEvent> Events { get; }
    public Practice() : this(rack:true) { }
    private Practice(bool rack)
    {
        Balls=balls.AsReadOnly();
        Events=events.AsReadOnly();
        Sunk=sunk.AsReadOnly();
        if(rack) Rack();
    }
    public Ball Cue => balls[0];
    public bool Active { get; private set; }
    public bool TimedOut { get; private set; }
    public int Tick { get; private set; }
    private bool freshRack;
    public void Rack(GameKind game=GameKind.EightBall, int? seed=null)
    {
        ResetLayout();
        freshRack=true;
        balls.Clear();
        balls.Add(new(0,new(Width/4,Height/2)));
        int[] order=RackOrder(game,seed);
        int[] rows=game switch { GameKind.NineBall=>[1,2,3,2,1], GameKind.TenBall=>[1,2,3,4], _=>[1,2,3,4,5] };
        int id=0;
        double gap=2*Radius+.00025;
        double run=gap*Math.Sqrt(3)/2;
        for(int row=0;row<rows.Length;row++)
            for(int col=0;col<rows[row];col++)
                balls.Add(new(order[id++],new(Width*.75+(row-(game==GameKind.NineBall?2:0))*run,
                    Height/2+(col-(rows[row]-1)*.5)*gap)));
        Active=TimedOut=false; Tick=0;
    }

    public bool Shoot(double angle,double power,V offset,double elevation=0)
    {
        if(Active || Cue.Pocketed || !double.IsFinite(angle) || !double.IsFinite(power)
            || !double.IsFinite(elevation) || elevation is <0 or >Physics.MaxElevation || power is < .05 or > 5 || offset.Z != 0 || !double.IsFinite(offset.Length) || offset.Length>.45000001)
            return false;
        events.Clear();
        ShotId++;
        FirstBallContact=null; FirstCushionContact=null;
        // Keep the wire power range and soft shots unchanged. The upper
        // part of the opening stroke ramps smoothly to a 10 m/s break.
        double extra=freshRack && balls.Skip(1).All(b=>!b.Pocketed) ? Math.Max(0,power-2.5) : 0;
        freshRack=false;
        (Cue.Velocity,Cue.Spin)=MotionPhysics.Strike(angle,power+.8*extra*extra,offset,elevation);
        Cue.Rolling=false; Active=true; TimedOut=false; Tick=0;
        return true;
    }

    private bool CanPlace(Ball moving,V position)
    {
        return position.X>=Radius && position.X<=Width-Radius && position.Y>=Radius && position.Y<=Height-Radius &&
            OnPlayingSurface(position) && !Mouth(position) &&
            !balls.Any(b=>b!=moving && !b.Pocketed && (position-b.Position).Length<2*Radius+.0001);
    }

    public bool PlaceCue(V position)
    {
        if(Active || !CanPlace(Cue,position)) return false;
        Cue.Position=position; Cue.Orientation=Quaternion.Identity; Cue.Velocity=Cue.Spin=default; Cue.Pocketed=Cue.Rolling=false;
        return true;
    }

    internal bool RespotEight() => Respot(8);
    internal bool Respot(int id)
    {
        var ball=balls.Find(b=>b.Id==id);
        if(ball is null || !ball.Pocketed || Active) return false;
        // Prefer the foot spot, then nearby open locations along the center line.
        for(int i=0;i<90;i++)
        {
            double offset=i==0?0:((i+1)/2)*(.5*Radius)*(i%2==0?-1:1);
            var p=new V(Width*.75+offset,Height/2);
            if(p.X<Radius || p.X>Width-Radius || Mouth(p) ||
                balls.Any(b=>!b.Pocketed&&(b.Position-p).Length<2*Radius+.0001)) continue;
            ball.Position=p; ball.Velocity=ball.Spin=default;
            ball.Orientation=Quaternion.Identity; ball.Pocketed=ball.Rolling=false; sunk.Remove(id);
            return true;
        }
        return false;
    }

    public const double SideMouth=.121;
    public const double CornerMouth=.1143;
    public static double PocketRadius(int index) => index is 1 or 4 ? SideMouth/2 : CornerMouth/2;
    public static V PocketWell(int index)
    {
        var p=Pockets[index];
        return p+new V(index is 1 or 4 ? 0 : p.X==0 ? -.013 : .013,p.Y==0 ? -.025 : .025);
    }

    private bool Mouth(V p)
    {
        for(int i=0;i<Pockets.Count;i++)
        {
            var d=p-PocketWell(i); var r=WellRadius(i);
            if(d.Dot(d)<r*r) return true;
        }
        return false;
    }

    public void Step()
    {
        if (!Active) return;
        ++Tick;
        Span<V> travel = stackalloc V[16];
        for (int i=0;i<balls.Count;i++)
        {
            var ball=balls[i];
            travel[i]=default;
            if (!ball.Moving) continue;
            var origin=ball.Position;
            var spin=ball.Spin;
            MotionPhysics.Cloth(ball,StepSeconds);
            travel[i]=ball.Position-origin;
            ball.Position=origin;
            var w=(spin+ball.Spin)*.5;
            double speed=w.Length;
            if (speed>1e-8)
            {
                var axis=new Vector3((float)(w.X/speed),(float)(w.Y/speed),(float)(w.Z/speed));
                var turn=Quaternion.CreateFromAxisAngle(axis,(float)(speed*StepSeconds));
                ball.Orientation=Quaternion.Normalize(turn*ball.Orientation);
            }
        }

        SweepStep(travel);
        bool moving=false;
        foreach(var b in balls)
        {
            // Keep contact positions in double precision. Rounding a ball
            // frozen to a rail into its face causes a spurious jaw hit.
            b.Velocity=b.Velocity.Round32; b.Spin=b.Spin.Round32;
            moving |= b.Moving;
        }
        if (moving && Tick>=480*90)
        {
            TimedOut=true;
            foreach(var b in balls) { b.Velocity=b.Spin=default; b.Rolling=false; }
        }
        Active=moving && !TimedOut;
    }

    // Resolve the earliest event against all balls and table surfaces, then
    // sweep the unused fraction of the same tick with the new velocities.
    private void SweepStep(Span<V> travel)
    {
        double seconds=StepSeconds;
        // Bound zero-time contacts in tightly packed clusters. When the
        // budget is exhausted, resume at the last safe point next tick.
        for(int iteration=0;iteration<128;iteration++)
        {
            double first=1;
            int mover=-1,other=-1,pocket=-1;
            V normal=default;
            for(int i=0;i<balls.Count;i++)
            {
                var a=balls[i];
                if(travel[i]==default) continue;
                if(FirstBoundary(a.Position,a.Position+travel[i],out var railTime,out var railNormal,out var hole) &&
                    railTime<=first)
                {
                    first=railTime; mover=i; other=-1; pocket=hole; normal=railNormal;
                }
                for(int j=0;j<balls.Count;j++)
                {
                    var b=balls[j];
                    if(b.Pocketed || i==j || j<i && travel[j]!=default) continue;
                    V delta=b.Position-a.Position;
                    V relative=travel[j]-travel[i];
                    if(Math.Abs(delta.X)>2*Radius+Math.Abs(relative.X) ||
                       Math.Abs(delta.Y)>2*Radius+Math.Abs(relative.Y)) continue;
                    if(FirstContact(delta,delta+relative,out var time,out var axis) &&
                       time<=first && (a.Velocity-b.Velocity).Dot(axis)>1e-10)
                    {
                        // Keep the cue first in contact events even when a
                        // moving object ball reaches a stationary cue.
                        first=time; mover=Math.Min(i,j); other=Math.Max(i,j);
                        pocket=-1; normal=i<j ? axis : axis*-1;
                    }
                }
            }
            for(int i=0;i<balls.Count;i++)
            {
                balls[i].Position+=travel[i]*first;
                travel[i]*=1-first;
            }
            if(mover<0) return;
            seconds*=1-first;
            var ball=balls[mover];
            if(other>=0)
            {
                var target=balls[other];
                if(ball.Id==0) FirstBallContact??=(ball.Position,target.Position);
                MotionPhysics.Impact(ball,target,normal);
                events.Add(new(Tick,ShotEventKind.Contact,ball.Id,target.Id));
                travel[other]=target.Velocity*seconds;
            }
            else if(pocket>=0)
            {
                events.Add(new(Tick,ShotEventKind.Pocket,ball.Id,pocket));
                if(ball.Id!=0) sunk.Add(ball.Id);
                ball.Pocketed=true; ball.Rolling=false; ball.Velocity=ball.Spin=default;
            }
            else
            {
                if(ball.Id==0) FirstCushionContact??=ball.Position;
                events.Add(new(Tick,ShotEventKind.Cushion,ball.Id));
                double angle=-Math.Atan2(normal.Y,normal.X);
                if(ball.Velocity.Dot(normal)>0)
                    (ball.Velocity,ball.Spin)=MotionPhysics.Rail(ball.Velocity,ball.Spin,angle);
                ball.Rolling=false;
            }
            travel[mover]=ball.Velocity*seconds;
            if(seconds<=0) return;
        }
    }

    internal static bool FirstContact(V from,V to,out double fraction,out V normal) =>
        SweepCircle(from,to,2*Radius,out fraction,out normal);

    private static bool SweepCircle(V from,V to,double radius,out double fraction,out V normal)
    {
        fraction=0; normal=default;
        var travel=to-from;
        var a=travel.Dot(travel);
        var b=from.Dot(travel);
        var c=from.Dot(from)-radius*radius;
        if(a<=1e-24 || b>=0) return false;
        // Two touching balls may begin the next collision sweep a few
        // floating-point units inside one another.
        if(c<=0)
        {
            normal=from.Unit;
            return true;
        }
        var disc=b*b-a*c;
        if(disc<0) return false;
        fraction=c/(-b+Math.Sqrt(disc));
        if(fraction is <0 or >1) return false;
        normal=(from+travel*fraction).Unit;
        return true;
    }

    // A render-only mirror used by the connected client, never by the authority.
    public void ShowFrame(TableFrame frame)
    {
        if(frame.Balls is not {Length: >0 and <=16} || frame.Balls[0]?.Id!=0 ||
            !Enum.IsDefined(frame.Options.Cloth) || !Enum.IsDefined(frame.Options.Pockets)) return;
        int seen=0;
        bool sameRack=balls.Count==frame.Balls.Length;
        for(int i=0;i<frame.Balls.Length;i++)
        {
            var b=frame.Balls[i];
            if(b is null || b.Id is <0 or >15 || (seen & (1<<b.Id))!=0 ||
               !double.IsFinite(b.X) || !double.IsFinite(b.Y)) return;
            seen|=1<<b.Id;
            if(sameRack && balls[i].Id!=b.Id) sameRack=false;
        }
        ConfigureConditions(frame.Options.Cloth,frame.Options.Pockets);
        // Simultaneous hits must use exactly the ordering chosen by the host.
        if(!sameRack)
        {
            ResetLayout();
            balls.Clear();
            foreach(var item in frame.Balls) balls.Add(new(item.Id,default));
        }
        ShotId=frame.PoolShotId;
        sunk.Clear(); if(frame.Sunk is not null) sunk.AddRange(frame.Sunk);
        for(int i=0;i<balls.Count;i++)
        {
            var b=balls[i];
            var item=frame.Balls[i];
            b.Position=new(item.X,item.Y);
            b.Velocity=b.Spin=default;
            b.Rolling=false;
            b.Orientation=new(item.Qx,item.Qy,item.Qz,item.Qw);
            b.Pocketed=item.Pocketed;
        }
        freshRack=!frame.Moving && frame.State.Phase==EightBallPhase.Break;
        Active=frame.Moving;
        Tick=frame.Tick;
    }

    public (V Center,Ball? Target) Guide(double angle)
    {
        var p=Cue.Position;
        var d=new V(Math.Cos(angle),Math.Sin(angle));
        var x=d.X>=0?(Width-Radius-p.X)/d.X:(Radius-p.X)/d.X;
        var y=d.Y>=0?(Height-Radius-p.Y)/d.Y:(Radius-p.Y)/d.Y;
        if(Math.Abs(d.X)<1e-12) x=double.PositiveInfinity;
        if(Math.Abs(d.Y)<1e-12) y=double.PositiveInfinity;
        double end=Math.Max(0,Math.Min(x,y)); Ball? target=null;
        foreach(var b in balls)
        {
            if(b.Id==0 || b.Pocketed) continue;
            var delta=b.Position-p; var along=d.Dot(delta);
            var disc=4*Radius*Radius-(delta-d*along).Dot(delta-d*along);
            if(along<=0 || disc<0) continue;
            var t=Math.Max(0,along-Math.Sqrt(disc));
            if(t>=end) continue;
            end=t; target=b;
        }
        return (p+d*end,target);
    }
}








