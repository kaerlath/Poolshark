using Poolshark.Core;

static class RoomChecks
{
    static void Require(bool result,string message) { if(!result) throw new Exception(message); }
    public static async Task Run()
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct=timeout.Token;
        var room=new Room(["one","two"],"watch",ct);
        var another=new Room(["3","4"],"different",ct);
        var otherStart=(await another.Join(-1)!.Out.Reader.ReadAsync(ct)).Frame!;
        Require(room.Role("Bearer one")==0 && room.Role("Bearer two")==1 &&
            room.Role("Bearer watch")==-1 && room.Role("Bearer different")==-2,"private credentials");
        var p1=room.Join(0)!;
        var p2=room.Join(1)!;
        var watcher=room.Join(-1)!;
        Require(room.Join(0) is null,"duplicate seat not allowed");
        var initial=await p1.Out.Reader.ReadAsync(ct);
        await p2.Out.Reader.ReadAsync(ct);
        await watcher.Out.Reader.ReadAsync(ct);
        room.Act(watcher,new("shoot",0,0,5));
        Require((await watcher.Out.Reader.ReadAsync(ct)).Kind=="rejected","spectator not allowed to shoot");
        room.Act(p2,new("shoot",0,0,5));
        Require((await p2.Out.Reader.ReadAsync(ct)).Kind=="rejected","wrong seat not allowed to shoot");
        room.Act(p1,new("shoot",7,0,5));
        Require((await p1.Out.Reader.ReadAsync(ct)).Kind=="rejected","stale revision rejected");
        await Task.Delay(85,ct);
        room.Act(p1,new("shoot",initial.Frame!.Seq,0,5));
        var moving=(await p1.Out.Reader.ReadAsync(ct)).Frame!;
        Require(moving.Moving,"server started the shot");
        room.Leave(p2);
        var reconnected=room.Join(1)!;
        var late=room.Join(-1)!;
        var mid=(await reconnected.Out.Reader.ReadAsync(ct)).Frame!;
        Require(mid.Moving && mid.Seq>=moving.Seq,"resumed player receives in-flight board");
        Require((await late.Out.Reader.ReadAsync(ct)).Frame is { Moving:true },"late spectator sees active shot");
        async Task<TableFrame> Final(Peer peer)
        {
            while(true)
            {
                if((await peer.Out.Reader.ReadAsync(ct)).Frame is { Moving:false } loaded && loaded.Seq>moving.Seq)
                    return loaded;
            }
        }
        var results=await Task.WhenAll(Final(p1),Final(reconnected),Final(watcher),Final(late));
        Require(results.All(r=>r.Seq==results[0].Seq && r.State==results[0].State &&
            r.Balls.SequenceEqual(results[0].Balls)),"identical server frames");
        var unrelated=(await another.Join(-1)!.Out.Reader.ReadAsync(ct)).Frame!;
        Require(unrelated.Seq==0 && unrelated.Tick==0 && unrelated.State.Phase==EightBallPhase.Break &&
            unrelated.Balls.SequenceEqual(otherStart.Balls),"second table untouched");
        var publicRoom=new Room(["hidden-one","hidden-two"],"hidden-watch",ct,"Public practice",new(GameKind.EightBall,Skill.Slop,TableStyle.Walnut,true,60));
        var host=publicRoom.Claim("Same Name @ World",false,CueStyle.Rosewood)!;
        var otherGuest=publicRoom.Claim("Same Name @ World",false,CueStyle.Rosewood)!;
        var viewer=publicRoom.Claim("Guest",true)!;
        Require(host.GuestId!=otherGuest.GuestId && host.Token!=otherGuest.Token &&
            host.Seat==0 && otherGuest.Seat==1 && viewer.Seat==-1,"guest IDs and tokens are independent from display names");
        Require(publicRoom.Claim("Third player",false) is null,"only two player seats per match");
        Require(publicRoom.Lookup("Bearer "+otherGuest.Token)==otherGuest,"ticket restores guest identity");
        var hostPeer=publicRoom.Join(host.Seat,host.GuestId)!;
        Require(publicRoom.Join(host.Seat,host.GuestId) is null,"ticket cannot be attached twice");
        var roster=(await hostPeer.Out.Reader.ReadAsync(ct)).Frame!.Guests!;
        Require(roster.Length==3 && roster.Any(g=>g.GuestId==host.GuestId && g.Connected),"roster identity and presence");
        var listing=publicRoom.Listing("abc")!;
        var published=System.Text.Json.JsonSerializer.Serialize(listing);
        Require(listing.Seats==2 && !published.Contains(host.Token) && !published.Contains(host.Name),"lobby omits names and secrets");
        Require(another.Listing("abc") is null,"admin tables are not listed");
        var viewerPeer=publicRoom.Join(-1,viewer.GuestId)!;
        var awaiting=(await viewerPeer.Out.Reader.ReadAsync(ct)).Frame!;
        Require(awaiting.Options.Guides && awaiting.Clock is {Running:false,SecondsLeft:60},"lobby rules reach spectator and waits for both seats");
        publicRoom.Act(hostPeer,new("shoot",awaiting.Seq,0,2));
        Require((await hostPeer.Out.Reader.ReadAsync(ct)).Frame is not {Moving:true},"cannot start timed shot before second seat");
        var secondPeer=publicRoom.Join(otherGuest.Seat,otherGuest.GuestId)!;
        await Task.Delay(80,ct);
        var initialStyle=(await viewerPeer.Out.Reader.ReadAsync(ct)).Frame!;
        Require(initialStyle.Clock is {Running:true} && initialStyle.Options.Table==TableStyle.Walnut && initialStyle.Guests!.Any(g=>g.Cue==CueStyle.Rosewood),"host table and guest cue style reach spectator");
        publicRoom.Act(viewerPeer,new("aim",initialStyle.Seq,0,2,Cue:CueStyle.Maple));
        Require(!viewerPeer.Out.Reader.TryRead(out _),"spectator cannot publish aim telemetry");
        publicRoom.Act(hostPeer,new("aim",initialStyle.Seq,.41,2,Elevation:.6,Cue:CueStyle.Azure));
        var styled=(await viewerPeer.Out.Reader.ReadAsync(ct)).Frame!;
        Require(styled.Seq==initialStyle.Seq && styled.Balls.SequenceEqual(initialStyle.Balls) &&
            styled.Aim is {Seat:0,Cue:CueStyle.Azure,Elevation:.6},"cue preview and live elevation reach spectator without changing physics revision");
        publicRoom.Act(hostPeer,new("shoot",styled.Seq,0,2,.2,0,Elevation:.6,Cue:CueStyle.Azure));
        Require((await viewerPeer.Out.Reader.ReadAsync(ct)).Frame is {Moving:true,Aim:null},"aim does not rate limit shot and accepted shot clears preview");
        var retained=new SeatHistory();
        const string endpoint="wss://poolshark-relay.invalid";
        retained.Remember(new(endpoint,"first",host.Token,0));
        retained.Remember(new(endpoint,"first",viewer.Token,-1));
        retained.Remember(new(endpoint,"second",otherGuest.Token,1));
        Require(retained.Find(endpoint+"/","first")?.Token==host.Token &&
            retained.Latest?.Token==otherGuest.Token,"spectating cannot overwrite remembered player seat");
        retained.Remember(new(endpoint,"eight","merchant-token",7));
        retained.Remember(new(endpoint,"eight","spectator-token",-1));
        Require(retained.Find(endpoint,"eight") is {Seat:7,Token:"merchant-token"},"Eighth merchant reconnects with the saved seat");
        Require(publicRoom.Join(host.Seat,viewer.GuestId,true) is null && !hostPeer.Replaced.IsCancellationRequested,
            "different guest cannot take over live seat");
        var resumed=publicRoom.Join(host.Seat,host.GuestId,true)!;
        Require(resumed is not null && hostPeer.Replaced.IsCancellationRequested,"same ticket replaces stale socket");
        var newSeatFrame=(await resumed!.Out.Reader.ReadAsync(ct)).Frame!;
        Require(newSeatFrame.Moving && newSeatFrame.Guests!.Any(g=>g.GuestId==host.GuestId&&g.Seat==0&&g.Connected),
            "replacement receives live snapshot as the same player");
        publicRoom.Leave(hostPeer);
        Require(publicRoom.Join(host.Seat,host.GuestId) is null,"stale socket cleanup cannot clear new seat");
        publicRoom.Leave(resumed);
        Require(publicRoom.ReleaseSeat(0,false)==SeatRelease.Released,"operator frees disconnected seat");
        Require(publicRoom.Lookup("Bearer "+host.Token) is null &&
            publicRoom.Join(host.Seat,host.GuestId,true) is null,"released ticket cannot reconnect");
        Require(publicRoom.ReleaseSeat(1,false)==SeatRelease.Busy,"ordinary removal protects active opponent");
        Require(publicRoom.ReleaseSeat(1,true)==SeatRelease.Released &&
            secondPeer.Replaced.IsCancellationRequested && secondPeer.EndReason=="admin_seat_removed",
            "explicit force evicts stale active socket");
        var replacement=publicRoom.Claim("Fresh player",false)!;
        Require(replacement.Seat==0 && replacement.Token!=host.Token,"freed seat can be assigned to a new guest");
        var admin=publicRoom.AdminView("public")!;
        Require(admin.Players[0].Name=="Fresh player" && !admin.Players[1].Claimed &&
            !System.Text.Json.JsonSerializer.Serialize(admin).Contains(replacement.Token),"admin roster omits seat tickets");
        Require(publicRoom.Close() && !publicRoom.Close() && viewerPeer.Replaced.IsCancellationRequested &&
            publicRoom.Listing("public") is null && publicRoom.Claim("Late player",false) is null,"close removes table and disconnects observers");
        Require(another.ReleaseSeat(0,true)==SeatRelease.PrivateRoom,"private fixed tickets cannot be released");
        var owned=new Room(["one","two"],"watch",ct,"Owner check");
        var hostTicket=owned.Claim("Host",false,owner:true)!;
        var playerTicket=owned.Claim("Player Two",false)!;
        var viewerTicket=owned.Claim("Viewer",true)!;
        var liveViewer=owned.Join(-1,viewerTicket.GuestId)!;
        Require(hostTicket.Ticket("test").Owner && !playerTicket.Owner,"only creator is issued owner marker");
        Require(owned.CloseAsOwner("Bearer "+playerTicket.Token)==OwnerClosure.Denied &&
            owned.CloseAsOwner("Bearer "+viewerTicket.Token)==OwnerClosure.Denied &&
            owned.CloseAsOwner("Bearer invalid")==OwnerClosure.Denied,"opponent and spectators cannot end a room");
        Require(owned.CloseAsOwner("Bearer "+hostTicket.Token)==OwnerClosure.Closed &&
            liveViewer.Replaced.IsCancellationRequested && owned.Listing("test") is null,"disconnected creator can end their room with original ticket");
        var reassigned=new Room(["one","two"],"watch",ct,"Reassigned");
        var original=reassigned.Claim("Owner",false,owner:true)!;
        Require(reassigned.ReleaseSeat(0,false)==SeatRelease.Released,"operator removes creator ticket");
        var next=reassigned.Claim("New first seat",false)!;
        Require(next.Seat==0 && !next.Owner && reassigned.CloseAsOwner("Bearer "+next.Token)==OwnerClosure.Denied &&
            reassigned.CloseAsOwner("Bearer "+original.Token)==OwnerClosure.Denied,"reassigned seat does not gain old ownership");
        Console.WriteLine("PASS owner-only closure, disconnected owner and reassigned seat guard");
        Console.WriteLine("PASS operator seat release, force guard, ticket revocation, reassignment and table closure");
        Console.WriteLine("PASS player-seat ticket retention, same-ticket stale socket takeover and mid-shot resume");
        Require(publicRoom.Join(host.Seat,host.GuestId) is null,"closed table rejects previous player");
        await PersistentDoubles(ct);
        await DoublesSeatChanges(ct);
        NamedPrivateSpectators(ct);
        await WinnerStays(ct);
        Console.WriteLine("PASS guest identities, duplicate-name seats, spectator role, safe public listings and reconnect");
        Console.WriteLine("PASS in-process relay authority: seats, stale/wrong-seat/spectator rejection, live shot, late join, seat reconnect, identical final snapshots, table isolation");
    }

    private static async Task WinnerStays(CancellationToken ct)
    {
        var room=new Room(["one","two"],"watch",ct,"Rotation",new(ShotClockSeconds:60,WinnerStays:true));
        var alice=room.Claim("Same Name",false,owner:true)!;
        Require(room.Claim("Old client",false) is null,"legacy client cannot reserve a rotation seat");
        var bob=room.Claim("Bob",false,rotationAware:true)!;
        var first=room.Claim("First",true)!;
        var second=room.Claim("Same Name",true)!;
        var third=room.Claim("Third",true)!;
        var p0=room.Join(0,alice.GuestId,rotationAware:true)!;
        var p1=room.Join(1,bob.GuestId,rotationAware:true)!;
        var w0=room.Join(-1,first.GuestId,rotationAware:true)!;
        var w1=room.Join(-1,second.GuestId,rotationAware:true)!;
        var w2=room.Join(-1,third.GuestId,rotationAware:true)!;
        RelayNotice Latest(Peer p)
        {
            RelayNotice? result=null;
            while(p.Out.Reader.TryRead(out var notice)) result=notice;
            return result??throw new Exception("No rotation snapshot received");
        }
        room.Act(w0,new("challenge",0));
        room.Act(w1,new("challenge",0));
        room.Act(w2,new("challenge",0));
        Require(Latest(p1).Frame!.Session!.Challenges!.Select(q=>q.GuestId).SequenceEqual([first.GuestId,second.GuestId,third.GuestId]),"FIFO challenge order");
        await Task.Delay(90,ct);
        room.Act(w0,new("leave-watch",0));
        Require(Latest(p1).Frame!.Session!.Challenges!.Select(q=>q.GuestId).SequenceEqual([second.GuestId,third.GuestId]),"leaving removes the queued viewer");
        for(int i=0;i<5;i++) room.TickClock(60);
        var result=Latest(w1);
        Require(result.CurrentSeat==0&&result.Frame!.State.Winner==1&&p0.Role==-1&&p1.Role==1,"winner stays and next connected challenger takes the losing seat");
        var session=result.Frame!.Session!;
        Require(session.Standings!.Any(s=>s.GuestId==alice.GuestId&&s.Losses==1)&&session.Standings!.Any(s=>s.GuestId==bob.GuestId&&s.Wins==1),
            "result credited to actual participants before changing seats");
        Require(room.Lookup("Bearer "+second.Token)?.Seat==0&&room.Lookup("Bearer "+alice.Token)?.Seat==-1,"original tokens follow participant identity, not seat");
        room.Act(w1,new("leave-watch",0));
        var fallback=Latest(w2);
        Require(fallback.CurrentSeat==0&&p1.Role==1,"a leave racing with seating advances the next challenger");
        room.Act(p0,new("ready-rack",1));
        Require(Latest(p0).Kind=="rejected","outgoing player cannot ready the rack");
        await Task.Delay(90,ct);
        room.Act(w2,new("ready-rack",1));
        room.Act(p1,new("ready-rack",1));
        Require(Latest(w2).Frame!.Session is {Rack:2},"winner and new challenger ready up");
        for(int i=0;i<5;i++) room.TickClock(60);
        var later=Latest(w2).Frame!.Session!.Standings!;
        Require(later.Any(s=>s.GuestId==third.GuestId&&s.Wins==1)&&later.Any(s=>s.GuestId==bob.GuestId&&s.Wins==1&&s.Losses==1),
            "session scores span different pairings");
        room.Close();
        Console.WriteLine("PASS Winner Stays FIFO, spectator exit, in-place seats, rematch readiness and participant scores");
    }

    private static void NamedPrivateSpectators(CancellationToken ct)
    {
        string encoded=Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("Maqali Irliq @ Mateus"));
        Require(Room.DisplayName(encoded)=="Maqali Irliq @ Mateus"&&Room.DisplayName("invalid!") is null,"private display name validation");
        var room=new Room(["one","two"],"watch",ct,options:new(ShotClockSeconds:60));
        var one=room.Join(0,displayName:"Lynnaes Krasikaz @ Mateus")!;
        var two=room.Join(1,displayName:Room.DisplayName(encoded))!;
        var observer=room.Join(-1,displayName:"Rin Sato @ Mateus")!;
        TableFrame Latest(Peer p)
        {
            TableFrame? frame=null;
            while(p.Out.Reader.TryRead(out var notice)) frame=notice.Frame??frame;
            return frame??throw new Exception("Missing named private snapshot");
        }
        var initial=Latest(observer);
        Require(initial.Guests is { } roster&&roster.Any(g=>g.Seat==0&&g.Name=="Lynnaes Krasikaz @ Mateus")&&
            roster.Any(g=>g.Seat==1&&g.Name=="Maqali Irliq @ Mateus")&&
            roster.Any(g=>g.Seat==-1&&g.Name=="Rin Sato @ Mateus"),"spectator sees player and viewer identities");
        for(int i=0;i<5;i++) room.TickClock(60);
        var seen=Latest(observer);
        var played=Latest(two);
        Require(seen.State.Winner==1&&seen.State==played.State&&seen.Feed!.SequenceEqual(played.Feed!)&&
            seen.Feed!.Last().Text=="Maqali Irliq @ Mateus won the rack.","players and spectators share final winner and feed");
        var late=room.Join(-1,displayName:"Late viewer")!;
        Require(Latest(late).State.Winner==1,"late spectator sees winner");
        room.Leave(one);
        Require(Latest(late).Guests!.Any(g=>g.Seat==0&&!g.Connected&&g.Name=="Lynnaes Krasikaz @ Mateus"),"disconnected seat retains name");
        room.Close();
        Console.WriteLine("PASS named private players and spectators, shared result/feed and late spectator result");
    }

    private static async Task DoublesSeatChanges(CancellationToken ct)
    {
        var room = new Room(["one", "two"], "watch", ct, "Flexible doubles", new(ShotClockSeconds: 60, Doubles: true));
        var owner = room.Claim("Host", false, owner: true)!;
        var successor = room.Claim("Successor", false, team: 1)!;
        var partner = room.Claim("Partner", false, team: 0)!;
        var fourth = room.Claim("Fourth", false, team: 1)!;
        var watcher = room.Claim("Watcher", true)!;
        var hostPeer = room.Join(0, owner.GuestId)!;
        var successorPeer = room.Join(1, successor.GuestId)!;
        var partnerPeer = room.Join(2, partner.GuestId)!;
        room.Join(3, fourth.GuestId);
        var watchPeer = room.Join(-1, watcher.GuestId)!;
        static RelayNotice Latest(Peer peer)
        {
            RelayNotice? result = null;
            while (peer.Out.Reader.TryRead(out var notice)) result = notice;
            return result ?? throw new Exception("Missing doubles notification");
        }

        var first = Latest(watchPeer).Frame!;
        room.Act(hostPeer, new("doubles-stand", first.Seq));
        var waiting = Latest(watchPeer).Frame!;
        Require(waiting.Session is { CanChangeSeats: true, WaitingForPlayers: true } &&
            waiting.Clock is { Running: false }, "standing pauses the rack and clock");
        var ownership = Latest(successorPeer);
        Require(ownership.CurrentOwner == true && Latest(hostPeer) is { CurrentSeat: -1, CurrentOwner: false },
            "ownership transfers to a seated player and the old host becomes a spectator");
        Require(room.CloseAsOwner("Bearer " + owner.Token) == OwnerClosure.Denied, "old host cannot close the table");
        room.Act(watchPeer, new("doubles-sit", waiting.Seq, TargetSeat: 0));
        var resumed = Latest(watchPeer);
        Require(resumed.CurrentSeat == 0 && resumed.Frame!.Session is { WaitingForPlayers: false, Rack: 1, ShooterSeat: 0 },
            "spectator takes the chosen chair and the rack resumes at the same turn");
        room.Act(partnerPeer, new("doubles-stand", resumed.Frame!.Seq));
        var vacancy = Latest(hostPeer).Frame!;
        await Task.Delay(85, ct);
        room.Act(hostPeer, new("doubles-sit", vacancy.Seq, TargetSeat: 2));
        Require(Latest(hostPeer) is { CurrentSeat: 2, CurrentOwner: false }, "old host can rejoin with the original connection");
        Require(room.CloseAsOwner("Bearer " + successor.Token) == OwnerClosure.Closed, "new host can close the table");
        Console.WriteLine("PASS doubles seat replacement, paused rack, host handoff and former host rejoin");
    }

    private static async Task PersistentDoubles(CancellationToken ct)
    {
        var room=new Room(["one","two"],"watch",ct,"Doubles",new(ShotClockSeconds:60,Doubles:true));
        var bob=room.Claim("Bob",false,owner:true)!;
        var tom=room.Claim("Tom",false,team:0)!;
        var bill=room.Claim("Bill",false,team:1)!;
        var mike=room.Claim("Mike",false,team:1)!;
        var guest=room.Claim("Pat",true)!;
        Require(bob.Seat==0&&bill.Seat==1&&tom.Seat==2&&mike.Seat==3,"partners share team, not seat");
        Require(room.Claim("Extra",false,team:0) is null&&room.Listing("test")!.TeamSeats!.SequenceEqual([2,2]),"doubles team capacities");
        var observer=room.Join(-1,guest.GuestId)!;
        var players=new[]{bob,bill,tom,mike};
        var peers=players.Take(3).Select(g=>room.Join(g.Seat,g.GuestId)!).ToList();
        TableFrame Latest()
        {
            TableFrame? result=null;
            while(observer.Out.Reader.TryRead(out var notice)) result=notice.Frame??result;
            return result??throw new Exception("Missing observer frame");
        }
        Require(Latest().Session is { WaitingForPlayers:true },"wait for all four players");
        peers.Add(room.Join(mike.Seat,mike.GuestId)!);
        var started=Latest();
        Require(started.Session is { WaitingForPlayers:false,ShooterSeat:0 } &&
            started.Guests!.Any(g=>g.Name=="Pat"&&g.Seat==-1&&g.Connected),"roster names and first doubles shooter");
        foreach(int seat in new[]{1,2,3,0})
        {
            room.TickClock(60);
            Require(Latest().Session?.ShooterSeat==seat,"timeout advances team and remembers partner");
        }
        room.TickClock(60);
        Require(Latest().Session is { Rack:1,HomeWins:0,AwayWins:1 },"score counted once");
        room.Act(observer,new("ready-rack",1));
        Require((await observer.Out.Reader.ReadAsync(ct)).Kind=="rejected","watcher cannot ready");
        room.Act(peers[0],new("ready-rack",1));
        Require(Latest().Session!.ReadySeats.SequenceEqual([0]),"finished rack can be accepted");
        room.Leave(peers[0]);
        Require(Latest().Session is { ReadySeats.Length:0,WaitingForPlayers:true },"disconnect clears ready without losing seat");
        peers[0]=room.Join(0,bob.GuestId,true)!;
        Require(Latest().Session is { Rack:1,WaitingForPlayers:false },"same ticket resumes completed rack");
        await Task.Delay(85,ct);
        foreach(var peer in peers) room.Act(peer,new("ready-rack",1));
        var next=Latest();
        Require(next.Session is { Rack:2,HomeWins:0,AwayWins:1,ShooterSeat:1,ReadySeats.Length:0 } &&
            next.State.Phase==EightBallPhase.Break&&next.Guests!.Length==5,"next rack keeps roster, score and options and alternates break");
        room.Act(peers[1],new("shoot",next.Seq,0,.05));
        // If the previous ready click is still in the rate-limit window, retry after it expires.
        await Task.Delay(90,ct);
        room.Act(peers[1],new("shoot",next.Seq,0,.05));
        var moving=Latest();
        Require(moving.Moving&&moving.Session is {ShooterSeat:1}&&moving.Session.NextSeats[1]==3,"shooter retains display during shot, partner is next");
        room.Close();
        Console.WriteLine("PASS doubles seats, rotation and timeout, spectator roster, unanimous rematch, reconnect and session score");
    }
}







