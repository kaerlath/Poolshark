using Poolshark.Core;

static class OnlineDartChecks
{
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
    public static async Task Run()
    {
        using var time=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var room=new Room(["one","two"],"watch",time.Token,"Competitive darts",new(Darts:DartDistance.Regulation));
        var a=room.Claim("Alice",false,owner:true)!;
        var b=room.Claim("Bob",false)!;
        var v=room.Claim("Viewer",true)!;
        Check(room.Join(0,a.GuestId) is null,"legacy client cannot join darts");
        var p0=room.Join(0,a.GuestId,dartsAware:true)!;
        var viewer=room.Join(-1,v.GuestId,dartsAware:true)!;
        var live=Latest(viewer).Frame!;
        Check(live.Darts is {Home:501,Away:501}&&live.Session?.WaitingForPlayers==true,"wait for two players");
        const double radius=.36;
        V singleOne=new(Math.Sin(DartBoard.Wedge)*radius,-Math.Cos(DartBoard.Wedge)*radius);
        DartInput hit(V aim)=>new(aim,.44,0,.10,1);
        room.Act(p0,new("dart-throw",live.Seq,Dart:hit(default)));
        Check(Latest(p0).Kind=="rejected","throw before opponent connects is rejected");
        var p1=room.Join(1,b.GuestId,dartsAware:true)!;
        live=Latest(viewer).Frame!;
        Check(live.Session?.WaitingForPlayers==false,"both players connected");

        room.Act(viewer,new("dart-throw",live.Seq,Dart:hit(default)));
        Check(Latest(viewer).Kind=="rejected","spectator cannot throw");
        room.Act(p1,new("dart-throw",live.Seq,Dart:hit(default)));
        Check(Latest(p1).Kind=="rejected","wrong seat cannot throw");
        await Task.Delay(90,time.Token);
        room.Act(p0,new("dart-throw",live.Seq,Dart:hit(new(double.NaN,0))));
        Check(Latest(p0).Kind=="rejected","malformed release cannot score");
        await Task.Delay(90,time.Token);
        var payload=System.Text.Json.JsonSerializer.Serialize(new RelayAction("dart-throw",live.Seq,Dart:hit(default)),Wire.Json);
        room.Act(p0,System.Text.Json.JsonSerializer.Deserialize<RelayAction>(payload,Wire.Json)!);
        var first=Latest(viewer).Frame!;
        Check(first.Darts is {Home:451,ThrowNumber:1,Last.Hit.Points:50}&&first.Darts==Latest(p0).Frame!.Darts,
            "server scores first dart and publishes the same frame");
        string wire=System.Text.Json.JsonSerializer.Serialize(first,Wire.Json);
        var decoded=System.Text.Json.JsonSerializer.Deserialize<TableFrame>(wire,Wire.Json)!;
        Check(decoded.Darts!.Visit.SequenceEqual(first.Darts!.Visit),"darts frame round-trips through JSON");
        await Task.Delay(190,time.Token);
        room.Act(p0,new("dart-throw",live.Seq,Dart:hit(default)));
        Check(Latest(p0).Kind=="rejected","stale throw cannot score twice");
        room.Leave(p1);
        var reconnect=room.Join(1,b.GuestId,true,dartsAware:true)!;
        p1=reconnect;
        live=Latest(viewer).Frame!;
        Check(Latest(reconnect).Frame!.Darts is {Home:451,Away:501,DartsUsed:1},"reconnect gets current visit");
        int homeThrows=1;
        while(live.Darts!.Winner is null&&live.Darts.ThrowNumber<25)
        {
            await Task.Delay(195,time.Token);
            bool home=live.Darts.Shooter==0;
            V aim=home?homeThrows++==9?singleOne:default:new(1.2,0);
            room.Act(home?p0:p1,new("dart-throw",live.Seq,Dart:hit(aim)));
            live=Latest(viewer).Frame!;
        }
        Check(live.Darts is {Winner:0,Home:0,Away:501,ResultHome:"Alice",ResultAway:"Bob"}&&
            live.Session is {HomeWins:1},"server validates double-out and preserves result names and session score");
        Check(room.TournamentOutcome.Winner==0,"winner exposed to tournament coordinator");
        await Task.Delay(90,time.Token);
        room.Act(p0,new("ready-rack",1)); room.Act(p1,new("ready-rack",1));
        var rematch=Latest(viewer).Frame!;
        Check(rematch.Darts is {Home:501,Away:501,Shooter:1,Winner:null,Visit.Length:0}&&rematch.Session is {Rack:2,HomeWins:1},
            "same-room rematch clears the board and alternates first throw");
        room.Close();
        Console.WriteLine("PASS online 501 authoritative score, seat permissions, duplicate rejection, spectator and reconnect snapshots, and rematch");
    }
    static RelayNotice Latest(Peer peer)
    {
        RelayNotice? latest=null;
        while(peer.Out.Reader.TryRead(out var n)) latest=n;
        return latest??throw new Exception("No frame");
    }
}
