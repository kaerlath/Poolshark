using System.Numerics;
namespace Poolshark.Core;

// Local practice geometry. The cushion noses, not the outer wood, define 100 x 50 in.
public sealed class Practice
{
    public const double Width=2.54, Height=1.27, StepSeconds=1.0/480, Radius=.028575;
    public static readonly IReadOnlyList<V> Pockets = Array.AsReadOnly(new V[]
        {new(0,0),new(Width/2,0),new(Width,0),new(0,Height),new(Width/2,Height),new(Width,Height)});
    private readonly Physics physics = new(Mu:.014);
    private readonly List<Ball> balls = new(16);
    public IReadOnlyList<Ball> Balls { get; }
    private readonly List<int> sunk=new();
    public IReadOnlyList<int> Sunk { get; }
    private readonly List<ShotEvent> events = new();
    public IReadOnlyList<ShotEvent> Events { get; }
    public Practice() { Balls = balls.AsReadOnly(); Events=events.AsReadOnly(); Sunk=sunk.AsReadOnly(); Rack(); }
    public Ball Cue => balls[0];
    public bool Active { get; private set; }
    public bool TimedOut { get; private set; }
    public int Tick { get; private set; }
    public void Rack(GameKind game=GameKind.EightBall)
    {
        balls.Clear(); events.Clear(); sunk.Clear();
        balls.Add(new(0,new(Width/4,Height/2)));
        int[] order=game==GameKind.NineBall?[1,2,3,4,9,5,6,7,8]:[1,10,2,11,8,3,4,12,5,13,14,6,15,7,9];
        int[] rows=game==GameKind.NineBall?[1,2,3,2,1]:[1,2,3,4,5];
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
        (Cue.Velocity,Cue.Spin)=physics.Strike(angle,power,offset,elevation);
        Cue.Rolling=false; Active=true; TimedOut=false; Tick=0;
        return true;
    }

    public bool PlaceCue(V position)
    {
        if(Active || position.Z != 0 || !double.IsFinite(position.X) || !double.IsFinite(position.Y)
            || position.X<Radius || position.X>Width-Radius || position.Y<Radius || position.Y>Height-Radius
            || Mouth(position) || balls.Skip(1).Any(b=>!b.Pocketed && (position-b.Position).Length<2*Radius+.0001))
            return false;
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

    private static bool Mouth(V p)
    {
        for(int i=0;i<Pockets.Count;i++)
        {
            var d=p-PocketWell(i); var r=PocketRadius(i);
            if(d.Dot(d)<r*r) return true;
        }
        return false;
    }

    private static bool SideLane(double x) => Math.Abs(x-Width/2)<=SideMouth/2-Radius*.78;
    private static int Capture(V p,V v)
    {
        // The ball has to cross the side-pocket throat, heading out of the cloth.
        // Passing beside the mouth or across it parallel to the rail does not count.
        if(SideLane(p.X))
        {
            if(p.Y<=.008 && v.Y<0) return 1;
            if(p.Y>=Height-.008 && v.Y>0) return 4;
        }
        for(int i=0;i<6;i++)
        {
            if(i is 1 or 4) continue;
            var corner=Pockets[i];
            double x=corner.X==0?p.X:Width-p.X, y=corner.Y==0?p.Y:Height-p.Y;
            double vx=corner.X==0?v.X:-v.X, vy=corner.Y==0?v.Y:-v.Y;
            if(x+y<.051 && Math.Abs(x-y)<.054 && vx+vy<0) return i;
        }
        return -1;
    }
    public void Step()
    {
        if (!Active) return;
        ++Tick;
        Span<V> from=stackalloc V[16];
        Span<bool> resolved=stackalloc bool[16];
        resolved.Clear();
        for(int i=0;i<balls.Count;i++)
        {
            var ball=balls[i];
            from[i]=ball.Position;
            if(!ball.Moving) continue;
            var before=ball.Spin;
            physics.Cloth(ball,StepSeconds);
            var w=(before+ball.Spin)*.5;
            var speed=w.Length;
            if(speed>1e-8)
            {
                var axis=new Vector3((float)(w.X/speed),(float)(w.Y/speed),(float)(w.Z/speed));
                var turn=Quaternion.CreateFromAxisAngle(axis,(float)(speed*StepSeconds));
                ball.Orientation=Quaternion.Normalize(turn*ball.Orientation);
            }
        }

        // A fixed step displaces even a full-power ball by < 20% of its diameter.
        // Four stable-order overlap passes handle packed-rack contacts.
        for(int pass=0;pass<4;pass++)
        {
            bool contact=false;
            for(int i=0;i<balls.Count-1;i++)
            {
                var a=balls[i]; if(a.Pocketed) continue;
                for(int j=i+1;j<balls.Count;j++)
                {
                    var b=balls[j]; if(b.Pocketed) continue;
                    var d=b.Position-a.Position;
                    if(d.Dot(d)>=4*Radius*Radius) continue;
                    var l=d.Length;
                    var n=l>1e-9? d*(1/l) : new V(1,0);
                    // For untouched pairs use the first contact, not the normal
                    // of the already-overlapping balls at the end of the tick.
                    if(pass==0 && !resolved[i] && !resolved[j] &&
                       FirstContact(from[j]-from[i],d,out var fraction,out var normal))
                    {
                        var ap=from[i]+(a.Position-from[i])*fraction;
                        var bp=from[j]+(b.Position-from[j])*fraction;
                        if(physics.Impact(a,b,normal))
                        {
                            events.Add(new(Tick,ShotEventKind.Contact,a.Id,b.Id));
                            var remaining=StepSeconds*(1-fraction);
                            a.Position=ap+a.Velocity*remaining-normal*.0000005;
                            b.Position=bp+b.Velocity*remaining+normal*.0000005;
                        }
                    }
                    else if(physics.Impact(a,b,n)) events.Add(new(Tick,ShotEventKind.Contact,a.Id,b.Id));
                    resolved[i]=resolved[j]=true;
                    d=b.Position-a.Position;
                    l=d.Length;
                    if(l<2*Radius)
                    {
                        n=l>1e-9? d*(1/l) : n;
                        var shift=n*((2*Radius-l+.000001)*.5);
                        a.Position-=shift; b.Position+=shift;
                    }
                    contact=true;
                }
            }
            foreach(var b in balls)
            {
                if(b.Pocketed) continue;
                var p=b.Position;
                int pocket=Capture(p,b.Velocity);
                if(pocket>=0)
                {
                    events.Add(new(Tick,ShotEventKind.Pocket,b.Id,pocket));
                    if(b.Id!=0) sunk.Add(b.Id);
                    b.Pocketed=true; b.Rolling=false; b.Velocity=b.Spin=default;
                    continue;
                }
                // Clearance through a mouth applies only on an outbound approach.
                bool top=SideLane(p.X)&&b.Velocity.Y<0, bottom=SideLane(p.X)&&b.Velocity.Y>0;
                bool cornerX=(p.Y<.061||p.Y>Height-.061) && (p.X<Radius&&b.Velocity.X<0||p.X>Width-Radius&&b.Velocity.X>0);
                bool cornerY=(p.X<.061||p.X>Width-.061) && (p.Y<Radius&&b.Velocity.Y<0||p.Y>Height-Radius&&b.Velocity.Y>0);
                double lowX=cornerX?-.006:Radius, highX=Width-lowX;
                double lowY=top||cornerY?-.006:Radius, highY=bottom||cornerY?Height+.006:Height-Radius;
                if(p.X<lowX) Rail(b,Math.PI,b.Velocity.X<0);
                if(p.X>highX) Rail(b,0,b.Velocity.X>0);
                if(p.Y<lowY) Rail(b,Math.PI/2,b.Velocity.Y<0);
                if(p.Y>highY) Rail(b,-Math.PI/2,b.Velocity.Y>0);
                b.Position=new(Math.Clamp(p.X,lowX,highX),Math.Clamp(p.Y,lowY,highY));
            }
            if(!contact) break;
        }

        bool moving=false;
        foreach(var b in balls)
        {
            b.Position=b.Position.Round32; b.Velocity=b.Velocity.Round32; b.Spin=b.Spin.Round32;
            moving |= b.Moving;
        }
        if (moving && Tick>=480*90)
        {
            TimedOut=true;
            foreach(var b in balls) { b.Velocity=b.Spin=default; b.Rolling=false; }
        }
        Active=moving && !TimedOut;
    }

    internal static bool FirstContact(V from,V to,out double fraction,out V normal)
    {
        fraction=0; normal=default;
        var travel=to-from;
        var a=travel.Dot(travel);
        var b=from.Dot(travel);
        var c=from.Dot(from)-4*Radius*Radius;
        if(a<=1e-20 || b>=0 || c<0) return false;
        var disc=b*b-a*c;
        if(disc<0) return false;
        // Stable form of the earlier quadratic root.
        fraction=c/(-b+Math.Sqrt(disc));
        if(fraction is <0 or >1) return false;
        normal=(from+travel*fraction).Unit;
        return true;
    }

    private void Rail(Ball b,double angle,bool approaching)
    {
        if(!approaching) return;
        events.Add(new(Tick,ShotEventKind.Cushion,b.Id));
        (b.Velocity,b.Spin)=physics.Rail(b.Velocity,b.Spin,angle);
        b.Rolling=false;
    }

    // A render-only mirror used by the connected client, never by the authority.
    public void ShowFrame(TableFrame frame)
    {
        if(balls.Count!=frame.Balls.Length) Rack(frame.Options.Game);
        sunk.Clear(); if(frame.Sunk is not null) sunk.AddRange(frame.Sunk);
        foreach(var item in frame.Balls)
        {
            var b=balls.Find(candidate=>candidate.Id==item.Id);
            if(b is null || !double.IsFinite(item.X) || !double.IsFinite(item.Y)) continue;
            b.Position=new(item.X,item.Y);
            b.Orientation=new(item.Qx,item.Qy,item.Qz,item.Qw);
            b.Pocketed=item.Pocketed;
        }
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








