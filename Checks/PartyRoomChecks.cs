using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Poolshark.Core;

static class PartyRoomChecks
{
    static void Require(bool ok,string reason) { if(!ok)throw new Exception(reason); }
    static T Read<T>(IResult result)=>result is IValueHttpResult {Value:T item}?item:throw new Exception($"Expected {typeof(T).Name}");
    static int? Status(IResult result)=>(result as IStatusCodeHttpResult)?.StatusCode;
    static TableFrame Latest(Peer peer)
    {
        TableFrame? frame=null;
        while(peer.Out.Reader.TryRead(out var notice))frame=notice.Frame??frame;
        return frame??throw new Exception("Expected a fresh table frame.");
    }
    static Peer Connect(Room room,string name,bool spectate=false)
    {
        var guest=room.Claim(name,spectate)!;
        return room.Join(guest.Seat,guest.GuestId)!;
    }

    public static async Task Run()
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct=timeout.Token;
        var rooms=new ConcurrentDictionary<string,Room>();
        var lobby=new Lobby(rooms,ct);
        var tournaments=new Tournaments(rooms,ct);
        var ten=new MatchOptions(Game:GameKind.TenBall,Cloth:ClothSpeed.Slow,Pockets:PocketSize.Tournament);
        var cut=new MatchOptions(Game:GameKind.Cutthroat,ShotClockSeconds:60);
        var survival=new MatchOptions(Game:GameKind.LastCueStanding,PoolPlayers:8,ShotClockSeconds:60);
        foreach(var options in new[]{ten,cut,survival,new MatchOptions(Cloth:ClothSpeed.Fast),new MatchOptions(Pockets:PocketSize.Casual)})
        {
            var request=new LobbyRequest("Host","Test table",Options:options);
            Require(Status(lobby.Create(request))==409,"Older clients cannot create upgraded tables");
            var host=Read<GuestTicket>(lobby.Create(request with {SupportsPool26=true}));
            Require(host.Pool26&&host.Owner&&host.Seat==0,"Relay confirms pool features");
            Require(Status(lobby.Enter(host.Code,new("Old")))==409&&Status(lobby.Enter(host.Code,new("Old",Spectate:true)))==409,
                "Incompatible players and spectators cannot join");
            var guest=Read<GuestTicket>(lobby.Enter(host.Code,new("Guest",SupportsPool26:true)));
            Require(guest is {Seat:1,Pool26:true},"Rejected joins do not take up seats");
            rooms[host.Code].Close();
        }
        foreach(var party in new[]{cut,survival})
            Require(Status(tournaments.Create(new("Host","Tournament",Options:party,SupportsPool26:true)))==400,"No party games in singles brackets");
        var tournament=new TournamentRequest("Host","Tournament",Options:ten);
        Require(Status(tournaments.Create(tournament))==409,"Ten-ball host capability check");
        var ticket=Read<TournamentTicket>(tournaments.Create(tournament with {SupportsPool26=true}));
        Require(ticket.Pool26&&Status(tournaments.Enter(ticket.Code,new("Legacy")))==409,"Ten-ball join capability check");
        Require(Read<TournamentTicket>(tournaments.Enter(ticket.Code,new("Guest",SupportsPool26:true))).Pool26,"Ten-ball tournament entry");

        var room=new Room(["a","b"],"c",ct,"Cutthroat",cut);
        var first=Connect(room,"First");
        var second=Connect(room,"Second");
        Require(Latest(first).Session!.WaitingForPlayers,"Cutthroat waits for all three seats");
        var third=Connect(room,"Third");
        room.TickClock(61);
        room.TickClock(61);
        var turn=Latest(first);
        Require(turn.State.Shooter==2&&turn.Session!.ShooterSeat==2&&turn.State.Lives!.SequenceEqual([5,5,5]),"Third cutthroat player can shoot");
        room.Leave(second);
        Require(Latest(first).Session!.WaitingForPlayers,"Disconnected opponent pauses party");
        room.TickClock(61);
        Require(room.Join(1,second.GuestId) is not null&&Latest(third).Session is {WaitingForPlayers:false,ShooterSeat:2},
            "Reconnect restores the same turn");
        room.Close();

        room=new Room(["a","b"],"c",ct,"Survival",survival);
        var peers=Enumerable.Range(0,8).Select(i=>Connect(room,$"Seat {i+1}")).ToArray();
        var spectator=Connect(room,"Observer",true);
        Require(room.Claim("Overflow",false) is null,"Eight-player capacity");
        for(int i=0;i<7;i++)room.TickClock(61);
        turn=Latest(spectator);
        Require(turn.Session!.ShooterSeat==7&&turn.State.Shooter==7&&turn.Statistics!.Length==8,"Seat eight to shoot");
        room.Act(peers[7],new("shoot",turn.Seq,Speed:.08));
        var end=await FollowShot(spectator,16,ct);
        Require(end.State.Shooter==0&&end.State.Lives!.All(n=>n==2)&&end.Statistics![7].Shots==1&&end.Statistics.Sum(s=>s.Shots)==1,
            "Life and shot stats are charged to the physical player");
        for(int i=0;i<15;i++)room.TickClock(61);
        end=Latest(spectator);
        Require(end.State.Winner==7&&end.State.Eliminated(6),"Last survivor wins even outside the first two seats");
        foreach(var peer in peers)
        {
            peer.LastAction=long.MinValue;
            room.Act(peer,new("ready-rack",1));
        }
        var replay=Latest(spectator);
        Require(replay.Session is {Rack:2,ShooterSeat:1}&&replay.State.Lives!.All(n=>n==3)&&replay.Statistics!.All(s=>s.Shots==0)&&
            replay.PoolSamples is null&&replay.ShotEvents is null,"Ready rematch resets state and rotates break");
        room.Close();

        room=new Room(["a","b"],"c",ct,"Ten-ball",ten);
        first=Connect(room,"Breaker");
        second=Connect(room,"Opponent");
        spectator=Connect(room,"Observer",true);
        turn=Latest(spectator);
        Require(turn.NeedsPlacement&&turn.Balls.Length==11&&turn.Options==ten,"Ten-ball layout and conditions reach the spectator");
        room.Act(first,new("place",turn.Seq,X:.039,Y:.635));
        first.LastAction=long.MinValue;
        room.Act(first,new("shoot",Latest(spectator).Seq,Angle:Math.PI,Speed:.12));
        end=await FollowShot(spectator,11,ct);
        Require(end.ShotEvents!.Any(e=>e.Kind==ShotEventKind.Cushion)&&end.State.Shooter==1&&end.NeedsPlacement,
            "Final frame carries cushion audio and ten-ball foul ruling");
        room.Act(second,new("place",end.Seq,X:.35,Y:.635));
        second.LastAction=long.MinValue;
        turn=Latest(second);
        room.Act(second,new("shoot",turn.Seq,Speed:.25));
        Require((await second.Out.Reader.ReadAsync(ct)).Kind=="rejected","Ten-ball requires a call after break");
        room.Close();
        Console.WriteLine("PASS multiplayer pool capabilities, party rotation, eight-seat rematch, ten-ball calls and spectator playback");
    }

    private static async Task<TableFrame> FollowShot(Peer peer,int count,CancellationToken ct)
    {
        var frame=(await peer.Out.Reader.ReadAsync(ct)).Frame!;
        Require(frame is {Moving:true,Tick:0,PoolShotId:>0,PoolSamples:null},"Shot begins with its initial pose");
        int previous=0,seen=0;
        while(frame.Moving)
        {
            frame=(await peer.Out.Reader.ReadAsync(ct)).Frame!;
            if(frame.PoolSamples is { } samples)
            {
                Require(samples.Length<=6,"Replay sample budget");
                foreach(var item in samples)
                {
                    Require(item.Tick>previous&&item.Tick<frame.Tick&&item.Balls.Length==count,"Ordered interior poses");
                    previous=item.Tick;
                    seen++;
                }
            }
            previous=frame.Tick;
        }
        Require(seen>0&&frame.PoolShotId==1&&!frame.Aborted,"Spectator receives and finishes the same shot");
        return frame;
    }
}
