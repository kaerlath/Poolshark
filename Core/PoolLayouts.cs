namespace Poolshark.Core;

public sealed partial class Practice
{
    public long ShotId { get; private set; }
    public int RackId { get; private set; }

    private void ResetLayout()
    {
        freshRack=false;
        RackId++;
        events.Clear();
        sunk.Clear();
        FirstBallContact=null;
        FirstCushionContact=null;
        Active=TimedOut=false;
        Tick=0;
    }

    // Only the table authority shuffles. Clients receive the actual layout.
    private static int[] RackOrder(GameKind game,int? seed)
    {
        var random=seed is int value?new Random(value):Random.Shared;
        int count=game switch { GameKind.NineBall=>9, GameKind.TenBall=>10, _=>15 };
        int[] order=Enumerable.Range(1,count).ToArray();
        random.Shuffle(order);
        void Pin(int slot,int number)
        {
            int i=Array.IndexOf(order,number);
            (order[slot],order[i])=(order[i],order[slot]);
        }
        if(game is GameKind.NineBall or GameKind.TenBall)
        {
            Pin(0,1);
            Pin(4,count);
        }
        else if(game==GameKind.EightBall)
        {
            Pin(4,8);
            int solid=random.Next(1,8),stripe=random.Next(9,16);
            bool left=random.Next(2)==0;
            Pin(10,left?solid:stripe);
            Pin(14,left?stripe:solid);
        }
        return order;
    }

    internal void RefillRack(GameKind game)
    {
        var last=events.ToArray();
        int elapsed=Tick,sessionRack=RackId;
        Rack(game);
        RackId=sessionRack; // Automatic refills belong to the same game and last-shot replay.
        Tick=elapsed;
        events.AddRange(last);
    }

    public Practice CopyLayout()
    {
        var copy=new Practice(rack:false);
        copy.ConfigureConditions(Cloth,PocketsSetting);
        copy.CopyBalls(this);
        return copy;
    }

    public bool RestoreLayout(Practice source)
    {
        if(Active||source.Active||source==this)return false;
        ResetLayout();
        CopyBalls(source);
        return true;
    }

    private void CopyBalls(Practice source)
    {
        freshRack=source.freshRack;
        balls.Clear();
        foreach(var ball in source.Balls)
            balls.Add(new Ball(ball.Id,ball.Position){Pocketed=ball.Pocketed,Orientation=ball.Orientation});
        sunk.AddRange(source.Sunk);
    }

    public bool EditBall(int id,V? location)
    {
        if(Active||balls.Find(b=>b.Id==id) is not { } ball)return false;
        if(id==0)return location is V cue&&PlaceCue(cue);
        if(location is V p)
        {
            if(!CanPlace(ball,p))return false;
            ball.Position=p;
        }
        freshRack=false;
        ball.Pocketed=location is null;
        ball.Spin=ball.Velocity=default;
        ball.Rolling=false;
        ball.Orientation=System.Numerics.Quaternion.Identity;
        events.Clear();
        sunk.Remove(id);
        return true;
    }
}
