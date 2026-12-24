using Poolshark.Core;

static class GuideUpgradeChecks
{
    private static void Require(bool passed,string message)
    {
        if(!passed)throw new Exception(message);
    }

    public static void Run()
    {
        var table=new Practice();
        var slow=GuideCalculator.Build(table,0,.05+4.95*.12,default,0);
        Require(slow.Contact is not null&&slow.Target is V apex&&(apex-table.Balls[1].Position).Length<1e-6,
            "A soft shot still reaches the apex after more than 1100 ticks");
        Require(!table.Active&&table.Tick==0&&table.Events.Count==0,"Preview leaves the original table intact");

        var bend=GuideCalculator.BuildLimited(table,0,.05+4.95*.30,new(.40,0),50*Math.PI/180);
        double travel=0;
        for(int i=1;i<bend.CuePath.Length;i++)travel+=(bend.CuePath[i]-bend.CuePath[i-1]).Length;
        Require(Math.Abs(bend.CuePath[^1].Y-table.Cue.Position.Y)>.05&&
            Math.Abs(travel-GuideCalculator.LimitedDistance)<.0002&&bend.Contact is null,
            "Limited guide bends with side spin and lift and clips by path length");

        foreach(var b in table.Balls.Skip(1))table.EditBall(b.Id,null);
        Require(table.EditBall(1,new(1.905,.635))&&table.PlaceCue(new(1.705,.635)),"Draw fixture");
        var draw=GuideCalculator.Build(table,0,2.03,new(0,-.40),0);
        Require(draw.CueAfter.Length>2&&draw.CueAfter[^1].X<draw.CueAfter[0].X-.05&&
            draw.ObjectAfter.Length>2&&draw.ObjectAfter[^1].X>draw.ObjectAfter[0].X,
            "After impact the object ball goes forward and the cue draws back");
        var shortGuide=GuideCalculator.BuildLimited(table,0,2.03,new(0,-.40),0);
        Require(shortGuide.CuePath[^1]==draw.Contact&&shortGuide.CueAfter.Length==0&&shortGuide.ObjectAfter.Length==0,
            "Limited stops at first contact without revealing the outgoing paths");
        foreach(var cloth in Enum.GetValues<ClothSpeed>())
        {
            table.ConfigureConditions(cloth,PocketSize.Tournament);
            var preview=GuideCalculator.Build(table,Math.PI,.22,default,0);
            var live=table.CopyLayout();
            Require(live.Shoot(Math.PI,.22,default),"Soft rollout fixture");
            while(live.Active)live.Step();
            Require(preview.CuePath[^1]==live.Cue.Position,$"Preview follows {cloth} cloth until the cue stops");
        }
        Console.WriteLine("PASS full and limited guides follow slow shots, cloth, curved shots and post-contact draw");

        foreach(var game in new[]{GameKind.TenBall,GameKind.Cutthroat,GameKind.LastCueStanding})
        {
            var options=new MatchOptions(Game:game,PoolPlayers:game==GameKind.LastCueStanding?8:2,
                Cloth:ClothSpeed.Fast,Pockets:PocketSize.Tournament);
            var match=new Match(options);
            int shooter=options.SeatsRequired-1;
            match.Rack(shooter);
            var frame=TableWire.Capture(match,0);
            int target=game==GameKind.LastCueStanding?8:1;
            var balls=frame.Balls.Select(b=>b.Id switch
            {
                0=>b with {X=1.27,Y=.69},
                _ when b.Id==target=>b with {X=1.27,Y=.35},
                10 when game==GameKind.TenBall=>b with {X=1.4,Y=.69},
                11 when game==GameKind.Cutthroat=>b with {X=1.4,Y=.69},
                _=>b with {Pocketed=true}
            }).ToArray();
            frame=frame with {State=frame.State with {Phase=EightBallPhase.OpenTable,BallInHand=false},Balls=balls,NeedsPlacement=false};
            foreach(var skill in Enum.GetValues<ComputerSkill>())
            {
                var plan=ComputerOpponent.Plan(frame,skill,123);
                Require(plan.Ball==target&&plan.Pocket is >=0 and <6,$"{game} seat {shooter+1} plans a legal {skill} shot");
            }
        }
        Console.WriteLine("PASS 10-ball, Cutthroat and eight-seat Last Cue Standing computer targeting");
    }
}
