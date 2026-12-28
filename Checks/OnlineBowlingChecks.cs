using System.Text.Json;
using Poolshark.Core;

static class OnlineBowlingChecks
{
    static void Check(bool ok,string label) { if(!ok) throw new Exception(label); }
    static RelayNotice Latest(Peer p)
    {
        RelayNotice? result=null;
        while(p.Out.Reader.TryRead(out var next)) result=next;
        return result??throw new Exception("No notice");
    }

    static void Format(BowlingFormat format,int seats,int winner)
    {
        var game=new BowlingMatch(format);
        for(int frame=0;frame<10;frame++)
            for(int i=0;i<seats;i++)
            {
                Check(game.Shooter==i,"Turns advance in seat order once per frame");
                if(i%2==0)
                {
                    game.Roll(BowlingCard.FullRack);
                    if(frame==9) { game.Roll(BowlingCard.FullRack); game.Roll(BowlingCard.FullRack); }
                }
                else
                {
                    game.Roll(31);
                    Check(game.Shooter==i&&game.Standing==992,"Second ball uses same player's standing pins");
                    game.Roll(0);
                }
            }
        var result=game.Snapshot(null);
        Check(game.Complete&&game.Winner==(winner<0?null:winner)&&result.Totals.Length==seats,"Match result covers every seat");
        if(BowlingMatch.Teams(format)) Check(result.Scores.SequenceEqual(new[]{300*seats/2,50*seats/2}),"Team scores are summed");
    }

    public static async Task Run()
    {
        Format(BowlingFormat.Singles2,2,0);
        Format(BowlingFormat.Singles3,3,-1);
        Format(BowlingFormat.Singles4,4,-1);
        Format(BowlingFormat.Teams2,4,0);
        Format(BowlingFormat.Teams4,8,0);
        using var time=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var room=new Room(["a","b"],"view",time.Token,"Teams",new(Bowling:BowlingFormat.Teams4));
        var guests=Enumerable.Range(0,8).Select(i=>room.Claim($"Player {i}",false,owner:i==0,team:i%2)!).ToArray();
        Check(guests.Select(g=>g.Seat).SequenceEqual(Enumerable.Range(0,8))&&room.Claim("Extra",false,team:1) is null,"Eight capped seats and explicit teams");
        var watcher=room.Claim("Watcher",true)!;
        Check(room.Join(-1,watcher.GuestId) is null,"Old clients cannot join bowling");
        var audience=room.Join(-1,watcher.GuestId,bowlingAware:true)!;
        var peers=guests.Select(g=>room.Join(g.Seat,g.GuestId,bowlingAware:true)!).ToArray();
        var latest=Latest(audience).Frame!;
        Check(latest.Session is {WaitingForPlayers:false}&&latest.Bowling?.Rolls.Length==8,"Everybody seated");
        float zone=latest.Bowling!.ReleaseCenter!.Value;
        var command=new RelayAction("bowl",latest.Seq,Bowl:new(.48f,.48f,1,.85f,zone,true,BallType.Pearl,1.3f,BowlSkin.Lightning));
        room.Act(audience,command);
        Check(Latest(audience).Kind=="rejected","Viewer cannot bowl");
        room.Act(peers[1],command);
        Check(Latest(peers[1]).Kind=="rejected","Out of turn");
        room.Act(peers[0],command with {Bowl=command.Bowl! with {Board=float.NaN}});
        Check(Latest(peers[0]).Kind=="rejected","Reject nonfinite release");
        await Task.Delay(110,time.Token);
        room.Act(peers[0],command);
        var shot=Latest(audience).Frame!;
        var replay=shot.Bowling!.Replay!;
        Check(replay.Shot.Target==.48f&&Math.Abs(shot.Bowling.ReleaseCenter!.Value-zone)>.054f,"Relay scores its own zone and advances it after a throw");
        Check(shot.Moving&&replay.Fallen==0&&replay.Number==1,"Relay owns gutter result");
        var wire=JsonSerializer.Serialize(shot,Wire.Json);
        var received=JsonSerializer.Deserialize<TableFrame>(wire,Wire.Json)!;
        Check(replay.Shot.Skin==BowlSkin.Lightning&&replay.Shot.Ball==BallType.Pearl&&replay.Shot.Spin==1.3f&&received.Bowling!.Replay==replay&&replay.Shot.Release(replay.Standing).Fallen==replay.Fallen,"Spectator replay round trip");
        await Task.Delay(135,time.Token);
        room.Leave(peers[7]);
        var returned=room.Join(7,guests[7].GuestId,true,bowlingAware:true)!;
        Check(Latest(returned).Frame!.Bowling!.Replay is {Number:1,ElapsedMs:>0},"Rejoin resumes in-flight replay");
        await Task.Delay(replay.DurationMs+220,time.Token);
        var settled=Latest(audience).Frame!;
        Check(!settled.Moving&&settled.Bowling!.Rolls[0][0].SequenceEqual(new[]{0})&&settled.Bowling.Shooter==0,"Score settles exactly once");
        room.Close();
        var match=new Room(["a","b"],"view",time.Token,"Bracket match",new(Bowling:BowlingFormat.Singles2),tournament:true);
        var left=match.ReserveTournamentSeat("Left",0);
        var right=match.ReserveTournamentSeat("Right",1);
        var p0=match.Join(0,left.GuestId,bowlingAware:true)!;
        match.Join(1,right.GuestId,bowlingAware:true);
        match.Act(p0,new("forfeit",Latest(p0).Frame!.Seq));
        Check(match.TournamentOutcome==(1,false),"Bowling outcome advances bracket");
        match.Close();
        Console.WriteLine("PASS bowling singles, team seating and totals, authority, spectator replay, reconnect, and tournament result");
    }
}

