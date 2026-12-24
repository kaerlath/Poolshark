using Poolshark.Core;

static class PoolUpgradeChecks
{
    static void Require(bool value,string what)
    {
        if(!value)throw new Exception("Pool upgrade: "+what);
    }
    static ShotEvent Hit(int n)=>new(1,ShotEventKind.Contact,0,n);
    static ShotEvent Pot(int n,int pocket=0)=>new(3,ShotEventKind.Pocket,n,pocket);
    public static void PlayThrough()
    {
        foreach(var kind in new[] {GameKind.TenBall,GameKind.Cutthroat,GameKind.LastCueStanding})
        {
            var options=new MatchOptions(kind,PoolPlayers:8);
            var match=new Match(options);
            match.Table.Rack(kind,482);
            int count=0;
            while(match.State.Winner is null&&count<250)
            {
                var skill=ComputerSkill.Intermediate;
                var board=TableWire.Capture(match,count);
                if(match.State.PushDecision)
                    Require(match.DecidePush(ComputerOpponent.ReturnPush(board)),"computer takes or returns table");
                if(match.NeedsPlacement)
                    Require(ComputerOpponent.Placement(board,skill) is V p&&match.PlaceCue(p),"computer placement");
                int player=match.State.Shooter;
                Require(!match.State.Eliminated(player),"active shooter");
                var shot=ComputerOpponent.Plan(TableWire.Capture(match,count),skill,4091+count);
                Require(match.Shoot(shot.Angle,shot.Speed,shot.English,false,shot.Ball,shot.Pocket,elevation:shot.Elevation),
                    $"{kind} shot {count} by seat {player+1} rejected");
                while(match.Table.Active)match.Step();
                Require(!match.Aborted,"computer shot settled");
                count++;
            }
            Require(match.State.Winner!=null&&match.Statistics.Sum(s=>s.Shots)==count,$"{kind} completed with stats");
            Console.WriteLine($"PASS {kind} · {count} shots · seat {match.State.Winner+1} wins");
        }
    }
    public static void Run()
    {
        var table=new Practice();
        var layouts=new HashSet<string>();
        for(int seed=0;seed<100;seed++)
        {
            table.Rack(seed:seed);
            var ids=table.Balls.Select(b=>b.Id).ToArray();
            Require(ids.Distinct().Count()==16&&ids[5]==8&&
                (ids[11]<8)!=(ids[15]<8)&&ids[11]!=8&&ids[15]!=8,"eight-ball rack constraints");
            layouts.Add(string.Join(",",ids));
            foreach(var kind in new[]{GameKind.NineBall,GameKind.TenBall})
            {
                table.Rack(kind,seed);
                int count=kind==GameKind.NineBall?9:10;
                Require(table.Balls.Count==count+1&&table.Balls[1].Id==1&&table.Balls[5].Id==count&&
                    table.Balls.Select(b=>b.Id).Distinct().Count()==count+1,"rotation rack");
            }
        }
        Require(layouts.Count>90,"randomization");
        var ten=new MatchOptions(GameKind.TenBall);
        var open=EightBallState.New with { Phase=EightBallPhase.OpenTable };
        var balls=new HashSet<int>{2,8,10};
        var last=new HashSet<int>{10};
        Ruling Ten(ShotEvent[] events,int called)=>PoolVariants.Resolve(ten,open,balls,events,called,1);
        Require(Ten([Hit(2),Pot(8,1)],8).State.Shooter==0,"legal combination continues");
        Require(Ten([Hit(2),Pot(8)],8).State is {Shooter:1,PushDecision:true,MissedCallChoice:true},"missed pocket choice");
        Require(Ten([Hit(8),Pot(8,1)],8).Foul==Foul.WrongFirstBall,"lowest ball first");
        Require(Ten([Hit(2),Pot(10)],8) is {RespotTen:true,State.Winner:null},"early ten spotted");
        Require(PoolVariants.Resolve(ten,EightBallState.New,balls,[Hit(2),Pot(10)]) is
            {RespotTen:true,State.PushAvailable:true,State.Winner:null},"ten break");
        Require(PoolVariants.Resolve(ten,open,last,[Hit(10),Pot(10,3)],10,3).State.Winner==0,"called ten wins");
        Require(PoolVariants.Resolve(ten,open,last,[Hit(10),Pot(10,3),Pot(0)],10,3) is
            {Foul:Foul.Scratch,RespotTen:true,State.Winner:null},"scratched ten");
        var actual=new Match(ten);
        Require(actual.NeedsPlacement&&actual.PlaceCue(new(.4,.4))&&actual.Shoot(0,.1,default,false),"ten opening");
        while(actual.Table.Active)actual.Step();
        Require(actual.PlaceCue(new(.5,.5))&&!actual.Shoot(0,1,default,false)&&!actual.Shoot(0,1,default,false,10,0)
            &&actual.Shoot(0,1,default,false,8,1),"call enforced, 8 eligible");
        var cut=new MatchOptions(GameKind.Cutthroat);
        Require(cut.SeatsRequired==3&&! (cut with {Doubles=true}).Valid,"fixed cutthroat seats");
        var groups=new HashSet<int>{1,6,11};
        Require(PoolVariants.Resolve(cut,open,groups,[Hit(6),Pot(6)]).State is {Shooter:0,Lives:[1,0,1]},"enemy pot");
        Require(PoolVariants.Resolve(cut,open,groups,[Hit(1),Pot(1)]).State is {Shooter:1,Lives:[0,1,1]},"self elimination");
        Require(PoolVariants.Resolve(cut,open,groups,[Hit(6),Pot(6),Pot(11)]).State.Winner==0,"last group wins");
        Require(PoolVariants.Resolve(cut,open,new HashSet<int>{1,6},[Hit(6),Pot(0)]) is
            {State.Lives:[1,2,1],State.BallInHand:true,Respotted.Length:2},"scratch restores opponents");
        var party=new MatchOptions(GameKind.LastCueStanding,PoolPlayers:8,ShotClockSeconds:60);
        Require(party.Valid&&!(party with {PoolPlayers=9}).Valid&&!(party with {PoolPlayers=1}).Valid&&
            !(party with {WinnerStays=true}).Valid,"party limits");
        for(int players=2;players<=8;players++)
        {
            var match=new Match(party with {PoolPlayers=players});
            for(int i=0;i<players*3-1;i++)
            {
                Require(match.State.Shooter==i%players&&match.State.Winner is null,"active seat");
                Require(match.AdvanceClock(60),"timed party turn");
            }
            Require(match.State.Winner==players-1,"last seat standing");
            match.Rack(players-1);
            Require(match.Shoot(0,.1,default,false),"party shot");
            while(match.Table.Active)match.Step();
            Require(match.Statistics[players-1].Shots==1&&match.State.Lives![players-1]==2&&match.State.Shooter==0,"miss and stats");
        }
        var survivors=open with {Lives=[2,0,1,0,0,0,0,0]};
        Require(PoolVariants.Resolve(party,survivors,last,[Hit(10),Pot(10)]) is
            {State.Shooter:2,Refill:true,State.Lives:[2,0,1,0,0,0,0,0]},"skip eliminated and replenish");
        Require(PoolVariants.Resolve(party,survivors,last,[Pot(0)]) is
            {State.Winner:2,State.BallInHand:false},"final scratch");
        var bank=new ShotEvent(2,ShotEventKind.Cushion,7);
        var stats=new PoolStats().Record([Hit(7),bank,Pot(7)],new(open,Foul.None))
            .Record([Hit(8),Pot(8)],new(open,Foul.None)).Record([Pot(0)],new(open,Foul.Scratch));
        Require(stats is {Shots:3,ScoringShots:2,Run:0,BestRun:2,Banks:1,Pots:2,Scratches:1},"stats");
        table.Rack();
        table.ConfigureConditions(ClothSpeed.Slow,PocketSize.Casual);
        Require(table.EditBall(8,new(.45,.45))&&table.EditBall(14,null)&&!table.EditBall(7,new(.45,.45)),"editable practice");
        var saved=PracticeDrill.Save(table);
        var before=table.CopyLayout();
        var frames=TableWire.CaptureBalls(table);
        Require(table.Shoot(0,1,default)&&!table.RestoreLayout(before)&&!table.EditBall(4,null),"cannot edit while running");
        while(table.Active)table.Step();
        Require(table.RestoreLayout(before)&&TableWire.CaptureBalls(table).SequenceEqual(frames),"exact shot reset");
        table.Rack();
        table.ConfigureConditions(default,default);
        Require(PracticeDrill.TryLoad(table,saved)&&table.Cloth==ClothSpeed.Slow&&table.PocketsSetting==PocketSize.Casual
            &&table.Balls.Single(b=>b.Id==14).Pocketed&&table.Balls.Single(b=>b.Id==8).Position==new V(.45,.45),"load saved drill");
        var unchanged=TableWire.CaptureBalls(table);
        Require(!PracticeDrill.TryLoad(table,"invalid")&&unchanged.SequenceEqual(TableWire.CaptureBalls(table)),"bad save is atomic");
        Console.WriteLine("PASS randomized racks, called 10-ball, Cutthroat, Last Cue Standing 2–8, statistics, saved drills and retry");
    }
}
