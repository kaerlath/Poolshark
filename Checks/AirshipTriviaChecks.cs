using Poolshark.Core;

static class AirshipTriviaChecks
{
    private static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    public static void Run()
    {
        Require(!new MatchOptions(BoardGame:BoardGameKind.Skyline,BoardSeats:6).Valid&&new MatchOptions(BoardGame:BoardGameKind.BrightTrial,BoardSeats:6).Valid,"Seat limits");
        Require(BoardGame.SkyPorts.Length==42&&BoardGame.SkyRoutes.Length==123,"Skyport route count");
        Require(BoardGame.SkyRoutes.GroupBy(r=>(r.A,r.B)).Count(g=>g.Count()==2)==22,"Parallel airways");
        Require(BoardGame.SkyRoutes.Select(r=>r.Length).Distinct().Count()==6,"Route lengths");
        Require(BoardGame.TrialSpaces.Length==61&&BoardGame.TrialSpaces.Count(s=>s.Seal)==6,"Trial layout");
        Require(BoardGame.TrialSpaces[BoardGame.TrialCenter].Links.Length==4,"Four center approaches");
        foreach(var kind in new[]{BoardGameKind.Skyline,BoardGameKind.BrightTrial})
        {
            var game=new BoardGame(kind,3);var random=new Random(9283);
            Require(!game.Apply(1,new(kind==BoardGameKind.Skyline?"sky-draw":"trial-roll"),out _),"Out-of-turn action");
            if(kind==BoardGameKind.Skyline)
            {
                Require(game.View(-1).Skyline is {Hand:null,Contracts:null},"Spectator sees private cards");
                Require(game.View(0).Skyline is {Hand:not null,Contracts:{Length:3}},"Player sees own cards");
                Require(!game.Apply(0,new("sky-claim",999,Color:0),out _),"Invalid route");
            }
            else
            {
                Require(!game.Apply(0,new("trial-move",BoardGame.TrialCenter),out _),"Premature center entry");
                Require(game.Apply(0,new("trial-roll"),out _),"Movement roll accepted");
                var rolled=game.View(0);var watched=game.View(-1);
                Require(rolled.BrightTrial is {Die:>=1 and <=6,Phase:"move"}&&rolled.BrightTrial.Destinations.Length>0,"Valid die and reachable spaces");
                Require(watched.BrightTrial!.Die==rolled.BrightTrial!.Die&&watched.ActionRevision==rolled.ActionRevision&&watched.BrightTrial.Destinations.SequenceEqual(rolled.BrightTrial.Destinations),"All viewers receive the same accepted roll and revision");
                Require(!game.Apply(0,new("trial-roll"),out _),"Second roll rejected");
                Require(game.View(0).ActionRevision==rolled.ActionRevision,"Rejected rolls do not restart the animation");
            }
            int actions=0;
            while(!game.Finished&&actions++<5000)
            {
                int actor=game.ActionSeat;
                var move=game.ChooseBotMove(ComputerSkill.Advanced,random);
                Require(game.Apply(actor,move,out var error),$"{kind} bot action {move.Kind}: {error}");
                if(kind==BoardGameKind.Skyline)Require(game.View(-1).Skyline is {Hand:null,Contracts:null},"Spectator private data");
            }
            Require(game.Finished&&game.View(-1).Winners.Length>0,$"{kind} game did not finish");
            Console.WriteLine($"{kind}: completed {actions} actions, winners {string.Join(",",game.View(-1).Winners)}");
        }
        foreach(var kind in new[]{BoardGameKind.Skyline,BoardGameKind.BrightTrial})
        {
            using var stop=new CancellationTokenSource();
            var room=new Room(["a","b"],"view",stop.Token,"New board",new(BoardGame:kind));
            var host=room.Claim("Host",false,owner:true)!;
            var opponent=room.Claim("Guest",false)!;
            var watcher=room.Claim("Watch",true)!;
            Require(room.Join(0,host.GuestId,boardAware:true)==null,"Old client should be rejected");
            var a=room.Join(0,host.GuestId,boardAware:true,skylineTrialAware:true)!;
            var b=room.Join(1,opponent.GuestId,boardAware:true,skylineTrialAware:true)!;
            var w=room.Join(-1,watcher.GuestId,boardAware:true,skylineTrialAware:true)!;
            RelayNotice Last(Peer p){RelayNotice? last=null;while(p.Out.Reader.TryRead(out var x))last=x;return last!;}
            var live=Last(a).Frame!;
            var watched=Last(w).Frame!;
            Require(!live.Session!.WaitingForPlayers&&watched.Board!.Kind==kind,"Room and spectator frame");
            if(kind==BoardGameKind.Skyline)Require(watched.Board!.Skyline is {Hand:null,Contracts:null}&&live.Board!.Skyline is {Hand:not null},"Relay private views");
            room.Act(a,new("board-act",live.Seq,Board:new(kind==BoardGameKind.Skyline?"sky-draw":"trial-roll",-1)));
            var changed=Last(w).Frame!;
            Require(changed.Board!.ActionRevision>live.Board!.ActionRevision,"Relay broadcasts action");
            room.Leave(b);
            Require(Last(w).Frame!.Session!.WaitingForPlayers,"Disconnect pauses");
            var resumed=room.Join(1,opponent.GuestId,true,boardAware:true,skylineTrialAware:true)!;
            var back=Last(resumed).Frame!;
            Require(!back.Session!.WaitingForPlayers,"Reconnect resumes");
            room.Act(resumed,new("board-act",back.Seq,Board:new("concede")));
            Require(Last(w).Frame!.Board!.Finished,"Concession reaches watcher");
            room.Close();
        }
        Console.WriteLine("Skyline and Bright Trial checks passed.");
    }
}



