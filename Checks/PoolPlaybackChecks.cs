using Poolshark.Core;

static class PoolPlaybackChecks
{
    public static void Run()
    {
        static void Require(bool passed,string test)
        {
            if(!passed)throw new InvalidOperationException(test);
        }
        var match=new Match();
        var live=new PoolPlayback();
        var local=new PoolPlayback();
        var table=match.Table;
        Require(match.Shoot(0,5,default,false),"Replay break setup");
        local.Record(table);
        var first=TableWire.Capture(match,1);
        live.Receive(first,1000);
        for(int i=0;i<16;i++){match.Step();local.Record(table);}
        var second=TableWire.Capture(match,2);
        live.Receive(second,1033);
        var view=live.Read(1067,null,0);
        Require(view.Balls![0].Position.X>first.Balls[0].X&&view.Balls[0].Position.X<second.Balls[0].X,
            "Interpolate live motion between relay frames");
        Require(Math.Abs(view.Balls[0].Orientation.Length()-1)<1e-5,"Unit quaternion for live ball spin");
        Require(live.Read(1090,null,view.Tick).Tick==16,"Hold last received position through a stall");
        var mid=second.Balls.ToArray();
        mid[0]=mid[0] with {X=1.4};
        var end=second.Balls.ToArray();
        end[0]=end[0] with {X=1.2,Pocketed=true};
        var settled=second with {Seq=3,Moving=false,Tick=32,Balls=end,
            PoolSamples=[new(24,mid)],ShotEvents=[new(24,ShotEventKind.Cushion,0),new(32,ShotEventKind.Pocket,0,1)]};
        live.Receive(settled,1100);
        live.Receive(settled,1120);
        var impact=live.Read(1120,24,22);
        Require(impact.Balls![0].Position.X==1.4&&impact.Impact==ShotEventKind.Cushion&&!impact.Balls[0].Pocketed,
            "Preserve intermediate impact and synchronize its sound");
        Require(live.Read(1120,24,24).Impact==null,"No duplicate sound on pause or repeated relay frames");
        Require(live.Read(1120,32,24) is {Impact:ShotEventKind.Pocket,Balls:[{Pocketed:true},..]},
            "Pocket state and sound occur at the recorded tick");
        Require(live.Read(1120,null,32).Balls==null,"Settled display returns to the authoritative board");
        live.Receive(first with {Seq=4,PoolShotId=first.PoolShotId+1},1200);
        Require(live.Read(1210,null,0).LastTick==0,"Discard prior replay on a new shot");

        while(table.Active){match.Step();local.Record(table);}
        var final=TableWire.CaptureBalls(table);
        var replay=local.Read(0,0,-1);
        Require(replay.Balls![0].Position.X==first.Balls[0].X&&replay.LastTick==table.Tick,
            "Local replay includes full shot");
        local.Read(0,table.Tick*.5,0);
        Require(final.SequenceEqual(TableWire.CaptureBalls(table)),"Scrubbing never mutates the live table");
        match.Rack();
        local.Record(table);
        Require(local.Read(0,null,0).LastTick==0,"Reracking clears replay");
        Console.WriteLine("PASS local replay, online interpolation, impact frames, sound timing and rack resets");
    }
}
