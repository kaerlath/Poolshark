using Poolshark.Core;

static class ComputerChecks
{
    private static void Require(bool ok,string why) { if(!ok) throw new Exception(why); }
    public static void Run()
    {
        foreach(var game in Enum.GetValues<GameKind>())
        foreach(var skill in Enum.GetValues<ComputerSkill>())
        {
            var match=new Match(new(Game:game));
            match.Rack(1);
            if(match.NeedsPlacement)
            {
                var ballInHand=ComputerOpponent.Placement(TableWire.Capture(match,0),skill);
                Require(ballInHand is V position&&position.X<=Practice.Width/4&&match.PlaceCue(position),"legal nine-ball starting placement");
            }
            var frame=TableWire.Capture(match,0);
            var shot=ComputerOpponent.Plan(frame,skill,3);
            Require(match.State.Shooter==1&&!match.Table.Active&&frame.Balls.SequenceEqual(TableWire.Capture(match,0).Balls),
                "planning doesn't touch the live rack");
            Require(match.Shoot(shot.Angle,shot.Speed,shot.English,false,shot.Ball,shot.Pocket,elevation:shot.Elevation),"computer break uses ordinary shoot path");
            while(match.Table.Active) match.Step();
            Require(!match.Aborted&&match.LastRuling is {Foul:not Foul.NoContact},"computer break reaches rack and settles");
        }
        var baseFrame=TableWire.Capture(new Match(),0);
        BallFrame At(int id,double x,double y)=>new(id,x,y,false,0,0,0,1);
        var pots=baseFrame with
        {
            State=new(EightBallPhase.Assigned,1,BallGroup.Stripes),
            Options=new(Skill:Skill.CallBallAndPocket),
            Balls=baseFrame.Balls.Select(b=>b.Id switch{0=>At(0,1.27,.69),1=>At(1,1.27,.35),8=>At(8,2.16,.45),
                9=>At(9,1.8,.38),_=>b with {Pocketed=true}}).ToArray()
        };
        foreach(var skill in Enum.GetValues<ComputerSkill>())
        {
            var shot=ComputerOpponent.Plan(pots,skill,5);
            Require(shot.Ball==1&&shot.Pocket is >=0 and <6&&shot.Speed is >=.05 and <=5&&shot.English.Length<=.45&&
                shot.Elevation is >=0 and <=Physics.MaxElevation,"only calls own ball and obeys shot limits");
            if(skill==ComputerSkill.Beginner) Require(shot.English==default&&shot.Elevation==0,"beginner uses center tip");
            if(skill==ComputerSkill.Intermediate) Require(shot.Elevation==0,"intermediate keeps cue level");
            var trial=new Practice();
            trial.ShowFrame(pots);
            Require(trial.Shoot(shot.Angle,shot.Speed,shot.English,shot.Elevation),"planned shot can be played");
            while(trial.Active) trial.Step();
            Require(trial.Events.Any(e=>e.Kind==ShotEventKind.Contact&&(e.Ball==0&&e.Other==1||e.Other==0&&e.Ball==1)),
                "computer takes a clear legal first contact");
        }
        var blocked=pots with {Balls=pots.Balls.Select(b=>b.Id==9?At(9,1.27,.52):b).ToArray()};
        Require(ComputerOpponent.ReturnPush(blocked)&&!ComputerOpponent.ReturnPush(pots),"push-out decision reacts to visible contact");
        using var stop=new CancellationTokenSource();
        stop.Cancel();
        try { ComputerOpponent.Plan(pots,ComputerSkill.Advanced,5,stop.Token); throw new Exception("cancelled plan ran"); }
        catch(OperationCanceledException) {}
        Console.WriteLine("PASS computer breaks, legal placement, calls, skill limits, push choices, cancellation, and non-mutating planning");
    }
}
