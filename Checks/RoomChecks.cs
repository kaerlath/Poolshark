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
            unrelated.Balls.SequenceEqual(initial.Frame.Balls),"second table untouched");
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
        Console.WriteLine("PASS player-seat ticket retention, same-ticket stale socket takeover and mid-shot resume");
        Require(publicRoom.Join(host.Seat,host.GuestId) is not null,"host can reconnect");
        Console.WriteLine("PASS guest identities, duplicate-name seats, spectator role, safe public listings and reconnect");
        Console.WriteLine("PASS in-process relay authority: seats, stale/wrong-seat/spectator rejection, live shot, late join, seat reconnect, identical final snapshots, table isolation");
    }
}




