using System.Numerics;

namespace Poolshark.Core;

// Only display state lives here. Neither the interpolated balls nor the replay
// position can be used as input to a shot, a ruling or the relay.
public sealed class PoolPlayback
{
    private const double TickMs=Practice.StepSeconds*1000;
    private const int DisplayDelayMs=50;
    private readonly object gate=new();
    private readonly List<PoolSample> samples=[];
    private readonly List<ShotEvent> events=[];
    private Ball[] display=[];
    private Practice? local;
    private int rack;
    private long shot;
    private bool moving;
    private double startMs,shownTick;
    private int latestTick=-1;

    public void Record(Practice table)
    {
        // Local shots run on the UI thread, at up to 480 physics steps/s.
        if(local!=table||rack!=table.RackId||shot!=table.ShotId)
        {
            Reset(table.RackId,table.ShotId);
            local=table;
        }
        if(!table.Active&&!moving||latestTick==table.Tick)return;
        latestTick=table.Tick;
        moving=table.Active;
        if(moving&&latestTick%4!=0&&events.Count==table.Events.Count)return;
        for(int i=events.Count;i<table.Events.Count;i++)events.Add(table.Events[i]);
        samples.Add(new(latestTick,TableWire.CaptureBalls(table)));
    }

    public void Receive(TableFrame frame,long receivedMs)
    {
        lock(gate)
        {
            if(!ValidPose(frame.Balls))return;
            int currentRack=frame.Session?.Rack??0;
            if(currentRack!=rack||frame.PoolShotId!=shot||frame.Tick<latestTick)
                Reset(currentRack,frame.PoolShotId);
            if(!frame.Moving&&!moving||frame.Tick<=latestTick)return;
            moving=frame.Moving;
            // Use the simulation clock between packets. The earliest observed
            // arrival offset avoids slowing or reversing the shot during jitter.
            startMs=Math.Min(startMs,receivedMs-frame.Tick*TickMs);
            if(frame.PoolSamples is { } intermediate)
                foreach(var sample in intermediate)
                    if(sample is {Balls:not null}&&sample.Tick>latestTick&&sample.Tick<frame.Tick&&
                       sample.Balls.Length==frame.Balls.Length&&ValidPose(sample.Balls))
                    {
                        samples.Add(sample);
                        latestTick=sample.Tick;
                    }
            samples.Add(new(frame.Tick,frame.Balls));
            latestTick=frame.Tick;
            int recordedThrough=events.Count==0?-1:events[^1].Tick;
            if(frame.ShotEvents is { } recent)
                foreach(var impact in recent)
                    if(impact.Tick>recordedThrough&&impact.Tick<=frame.Tick)events.Add(impact);
        }
    }

    // A custom relay can supply malformed poses. Only display a complete set
    // of known ball IDs so a bad sample cannot index past the renderer palette.
    private static bool ValidPose(BallFrame[] balls)
    {
        int ids=0;
        foreach(var ball in balls)
        {
            if(ball is null||ball.Id<0||ball.Id>=balls.Length||(ids&(1<<ball.Id))!=0||
               !double.IsFinite(ball.X)||!double.IsFinite(ball.Y))return false;
            ids|=1<<ball.Id;
        }
        return true;
    }

    private void Reset(int newRack,long newShot)
    {
        samples.Clear();
        events.Clear();
        rack=newRack;
        shot=newShot;
        moving=false;
        latestTick=-1;
        startMs=double.PositiveInfinity;
        shownTick=0;
    }

    public readonly record struct View(long Shot,int Rack,int FirstTick,int LastTick,double Tick,
        bool Moving,IReadOnlyList<Ball>? Balls,ShotEventKind? Impact);

    // Returned balls are owned by the UI thread and reused on its next read.
    public View Read(long nowMs,double? replayTick,double previousTick)
    {
        lock(gate)
        {
            if(samples.Count==0)return new(shot,rack,0,0,0,false,null,null);
            int first=samples[0].Tick,last=samples[^1].Tick;
            bool interpolate=local is null&&moving;
            double tick;
            if(replayTick is double requested)tick=Math.Clamp(requested,first,last);
            else if(interpolate)
            {
                tick=Math.Clamp((nowMs-startMs-DisplayDelayMs)/TickMs,first,last);
                shownTick=tick=Math.Max(shownTick,tick);
            }
            else tick=latestTick;
            ShotEventKind? sound=null;
            // Select one sound when many balls collide during the same frame.
            // Skip old impacts after a long hitch or when joining mid-shot.
            double cutoff=Math.Max(previousTick,tick-100/TickMs);
            for(int i=events.Count-1;i>=0&&events[i].Tick>cutoff;i--)
            {
                if(events[i].Tick>tick)continue;
                sound=events[i].Kind;
                if(sound==ShotEventKind.Pocket)break;
            }
            return new(shot,rack,first,last,tick,moving,
                interpolate||replayTick.HasValue?Interpolate(tick):null,sound);
        }
    }

    private Ball[] Interpolate(double tick)
    {
        int low=0,high=samples.Count-1;
        while(low<high)
        {
            int mid=(low+high+1)/2;
            if(samples[mid].Tick<=tick)low=mid;
            else high=mid-1;
        }
        var a=samples[low];
        var b=samples[Math.Min(low+1,samples.Count-1)];
        float fraction=a.Tick==b.Tick?0:(float)((tick-a.Tick)/(b.Tick-a.Tick));
        if(display.Length!=a.Balls.Length)display=new Ball[a.Balls.Length];
        for(int i=0;i<display.Length;i++)
        {
            var from=a.Balls[i];
            var to=b.Balls[i];
            // A respotted ball must appear directly at its new location.
            if(from.Pocketed||from.Id!=to.Id)to=from;
            if(display[i]?.Id!=from.Id)display[i]=new Ball(from.Id,default);
            var ball=display[i];
            ball.Position=new(from.X+(to.X-from.X)*fraction,from.Y+(to.Y-from.Y)*fraction);
            ball.Pocketed=from.Pocketed;
            ball.Orientation=Quaternion.Slerp(new(from.Qx,from.Qy,from.Qz,from.Qw),
                new(to.Qx,to.Qy,to.Qz,to.Qw),fraction);
        }
        return display;
    }
}
