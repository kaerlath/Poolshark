namespace Poolshark.Core;

public sealed record GuideProjection(V[] CuePath,V? Contact,V? Target,V? ObjectEnd,V? CueEnd)
{
    public V[] CueAfter { get; init; } = [];
    public V[] ObjectAfter { get; init; } = [];
}

public static class GuideCalculator
{
    public const double LimitedDistance=12*Practice.Radius;

    // Geometric endpoint for callers that only supply a heading.
    public static V LimitedEnd(Practice table,double angle)
    {
        var start=table.Cue.Position;
        var step=new V(Math.Cos(angle),Math.Sin(angle))*LimitedDistance;
        var end=start+step;
        double nearest=table.FirstBoundary(start,end,out var rail,out _,out _)?rail:1;
        foreach(var ball in table.Balls)
            if(ball.Id!=0&&!ball.Pocketed &&
                Practice.FirstContact(ball.Position-start,ball.Position-end,out var fraction,out _) && fraction<nearest)
                nearest=fraction;
        return start+step*nearest;
    }

    public static GuideProjection BuildLimited(Practice table,double angle,double power,V offset,double elevation)
        =>Project(table,angle,power,offset,elevation,true);

    public static GuideProjection Build(Practice table,double angle,double power,V offset,double elevation)
        =>Project(table,angle,power,offset,elevation,false);

    private static GuideProjection Project(Practice table,double angle,double power,V offset,double elevation,bool limited)
    {
        var simulation=table.CopyLayout();
        var incoming=new Trace(simulation.Cue.Position,limited?LimitedDistance:double.PositiveInfinity);
        if(!table.Active&&simulation.Shoot(angle,power,offset,elevation))
        {
            // Use the same clock, contact ordering, rounding and table conditions as the shot.
            while(simulation.Active)
            {
                simulation.Step();
                if(simulation.Events.Count==0)
                {
                    if(incoming.Advance(simulation.Cue.Position))break;
                    continue;
                }

                var first=simulation.Events[0];
                if(first.Kind==ShotEventKind.Contact&&simulation.FirstBallContact is { } contact)
                {
                    bool clipped=incoming.Advance(contact.Cue);
                    if(!limited&&!clipped)
                    {
                        int id=first.Ball==0?first.Other:first.Ball;
                        return Outgoing(simulation,incoming.Finish(),contact,simulation.Balls.First(b=>b.Id==id));
                    }
                }
                else incoming.Advance(simulation.FirstCushionContact??simulation.Cue.Position);
                break;
            }
        }
        return new(incoming.Finish(),null,null,null,null);
    }

    // The direction immediately after impact can be reversed by draw. Follow each
    // ball independently until the next collision, pocket, stop or preview limit.
    private static GuideProjection Outgoing(Practice simulation,V[] incoming,(V Cue,V Object) contact,Ball target)
    {
        var cuePath=new Trace(contact.Cue,.38);
        var objectPath=new Trace(contact.Object,.55);
        bool cueDone=false,objectDone=false;
        int nextEvent=1;
        const int previewTicks=(int)(1.5/Practice.StepSeconds);
        for(int elapsed=0;elapsed<=previewTicks;elapsed++)
        {
            if(!cueDone)cueDone=cuePath.Advance(simulation.Cue.Position)||!simulation.Cue.Moving;
            if(!objectDone)objectDone=objectPath.Advance(target.Position)||!target.Moving;
            while(nextEvent<simulation.Events.Count)
            {
                var hit=simulation.Events[nextEvent++];
                cueDone|=hit.Ball==0||hit.Kind==ShotEventKind.Contact&&hit.Other==0;
                objectDone|=hit.Ball==target.Id||hit.Kind==ShotEventKind.Contact&&hit.Other==target.Id;
            }
            if(cueDone&&objectDone||!simulation.Active||elapsed==previewTicks)break;
            simulation.Step();
        }
        var cue=cuePath.Finish();
        var obj=objectPath.Finish();
        return new(incoming,contact.Cue,contact.Object,obj.Length>1?obj[^1]:null,cue.Length>1?cue[^1]:null)
            {CueAfter=cue,ObjectAfter=obj};
    }

    private sealed class Trace(V origin,double remaining)
    {
        private readonly List<V> points=[origin];
        private V previous=origin;

        // Measure travel on every tick, only emitting enough vertices to draw the curve.
        public bool Advance(V position)
        {
            var delta=position-previous;
            double distance=delta.Length;
            if(distance>=remaining)
            {
                previous+=delta*(remaining/distance);
                return true;
            }
            remaining-=distance;
            previous=position;
            if((position-points[^1]).Length>=.012)points.Add(position);
            return false;
        }

        public V[] Finish()
        {
            if(points[^1]!=previous)points.Add(previous);
            return points.ToArray();
        }
    }
}
