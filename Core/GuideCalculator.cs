namespace Poolshark.Core;

public sealed record GuideProjection(V[] CuePath,V? Contact,V? Target,V? ObjectEnd,V? CueEnd);

public static class GuideCalculator
{
    public const double LimitedDistance=12*Practice.Radius;
    public static V LimitedEnd(Practice table,double angle)
    {
        var start=table.Cue.Position;
        var end=Limit(start,new V(Math.Cos(angle),Math.Sin(angle))*LimitedDistance);
        double nearest=1;
        foreach(var ball in table.Balls)
            if(ball.Id!=0&&!ball.Pocketed &&
                Practice.FirstContact(ball.Position-start,ball.Position-end,out var fraction,out _) && fraction<nearest)
                nearest=fraction;
        return start+(end-start)*nearest;
    }

    // Same cloth/strike/contact models as Practice. Short preview ends at the
    // first contact or cushion; outgoing branches are direction hints only.
    public static GuideProjection Build(Practice table,double angle,double power,V offset,double elevation)
    {
        var physics=new Physics(Mu:.014);
        var cue=new Ball(0,table.Cue.Position);
        (cue.Velocity,cue.Spin)=physics.Strike(angle,power,offset,elevation);
        var trace=new List<V> {cue.Position};
        for(int i=1;i<=1100 && cue.Moving;i++)
        {
            var previous=cue.Position;
            physics.Cloth(cue,Practice.StepSeconds);
            var p=cue.Position;
            double best=double.PositiveInfinity;
            Ball? hit=null; V normal=default;
            foreach(var target in table.Balls)
            {
                if(target.Id==0||target.Pocketed) continue;
                if(Practice.FirstContact(target.Position-previous,target.Position-p,out var t,out var n) && t<best)
                { best=t; normal=n; hit=target; }
            }
            if(hit is not null)
            {
                var contact=previous+(p-previous)*best;
                trace.Add(contact);
                var obj=new Ball(hit.Id,hit.Position);
                physics.Impact(cue,obj,normal);
                return new(trace.ToArray(),contact,hit.Position,
                    obj.Velocity.Length>.015?Limit(hit.Position,obj.Velocity.Unit*.55):null,
                    cue.Velocity.Length>.015?Limit(contact,cue.Velocity.Unit*.38):null);
            }
            if(!OnCloth(p)) { trace.Add(Limit(previous,p-previous)); break; }
            if(i%6==0 || !cue.Moving) trace.Add(p);
        }
        return new(trace.ToArray(),null,null,null,null);
    }

    private static bool OnCloth(V p) => p.X>=Practice.Radius&&p.X<=Practice.Width-Practice.Radius&&
        p.Y>=Practice.Radius&&p.Y<=Practice.Height-Practice.Radius;
    private static V Limit(V p,V delta)
    {
        double k=1;
        if(delta.X>0) k=Math.Min(k,(Practice.Width-Practice.Radius-p.X)/delta.X);
        else if(delta.X<0) k=Math.Min(k,(Practice.Radius-p.X)/delta.X);
        if(delta.Y>0) k=Math.Min(k,(Practice.Height-Practice.Radius-p.Y)/delta.Y);
        else if(delta.Y<0) k=Math.Min(k,(Practice.Radius-p.Y)/delta.Y);
        return p+delta*Math.Clamp(k,0,1);
    }
}

