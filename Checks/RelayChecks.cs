using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text.Json;
using Poolshark.Core;

static class RelayChecks
{
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    record Tickets(string Table,string PlayerOne,string PlayerTwo,string Spectator);
    static void Check(bool ok,string message) { if(!ok) throw new Exception(message); }

    public static async Task Run(string address,string key)
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(34));
        var ct=timeout.Token;
        var root=new Uri(address);
        var ws=new UriBuilder(root){Scheme=root.Scheme=="https"?"wss":"ws"}.Uri;
        using var http=new HttpClient { BaseAddress=root };
        var unauthorized=await http.PostAsync("/tables",null,ct);
        Check(unauthorized.StatusCode==HttpStatusCode.Unauthorized,"anonymous creation rejected");
        http.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",key);
        async Task<Tickets> Create()
        {
            using var response=await http.PostAsync("/tables",null,ct);
            response.EnsureSuccessStatusCode();
            return JsonSerializer.Deserialize<Tickets>(await response.Content.ReadAsStringAsync(ct),Json)!;
        }
        var tickets=await Create();
        var second=await Create();
        async Task<ClientWebSocket> Connect(Tickets table,string ticket,int role)
        {
            var socket=new ClientWebSocket();
            socket.Options.AddSubProtocol(TableWire.Protocol);
            socket.Options.SetRequestHeader("Authorization","Bearer "+ticket);
            await socket.ConnectAsync(new Uri(ws,$"/tables/{table.Table}/ws"),ct);
            var welcome=await Read(socket,ct);
            Check(welcome.Kind=="welcome" && welcome.Seat==role,"authenticated role");
            return socket;
        }
        using var p1=await Connect(tickets,tickets.PlayerOne,0);
        using var p2=await Connect(tickets,tickets.PlayerTwo,1);
        using var watcher=await Connect(tickets,tickets.Spectator,-1);
        using var other=await Connect(second,second.Spectator,-1);
        var a=(await Read(p1,ct)).Frame!;
        var b=(await Read(p2,ct)).Frame!;
        var w=(await Read(watcher,ct)).Frame!;
        var isolated=(await Read(other,ct)).Frame!;
        Check(a.Seq==b.Seq && a.Seq==w.Seq && a.Seq==0,"initial snapshots");
        await Send(watcher,new("shoot",a.Seq,0,5),ct);
        Check((await Read(watcher,ct)).Kind=="rejected","spectator mutation rejected");
        await Send(p2,new("shoot",a.Seq,0,5),ct);
        Check((await Read(p2,ct)).Kind=="rejected","wrong-seat mutation rejected");
        await Send(p1,new("shoot",a.Seq+100,0,5),ct);
        Check((await Read(p1,ct)).Kind=="rejected","stale revision rejected");
        await Task.Delay(90,ct);
        await Send(p1,new("shoot",a.Seq,0,5),ct);
        var start=(await Read(p1,ct)).Frame!;
        Check(start.Moving && start.Seq>a.Seq,"accepted break starts");
        using var reconnect=await Connect(tickets,tickets.Spectator,-1);
        var joined=(await Read(reconnect,ct)).Frame!;
        Check(joined.Seq>=start.Seq && joined.Moving,"late spectator snapshots in-flight shot");
        // Disconnect seat two, then reclaim that seat using the same private token.
        p2.Abort();
        ClientWebSocket? restored=null;
        for(int i=0;i<15&&restored is null;i++)
        {
            try { restored=await Connect(tickets,tickets.PlayerTwo,1); }
            catch(WebSocketException) { await Task.Delay(30,ct); }
        }
        using var playerAgain=restored??throw new Exception("Rejoin failed");
        Check((await Read(playerAgain,ct)).Frame is { Moving:true } resume && resume.Seq>=start.Seq,"player reconnects in-flight");
        async Task<TableFrame> Final(ClientWebSocket socket)
        {
            while(true)
            {
                var msg=await Read(socket,ct);
                if(msg.Frame is { Moving:false } settled && settled.Seq>start.Seq) return settled;
            }
        }
        var ends=await Task.WhenAll(Final(p1),Final(playerAgain),Final(watcher),Final(reconnect));
        Check(ends.All(f=>f.Seq==ends[0].Seq && f.State==ends[0].State && f.Balls.SequenceEqual(ends[0].Balls)),"same authoritative final frame");
        using var otherAgain=await Connect(second,second.Spectator,-1);
        var otherFrame=(await Read(otherAgain,ct)).Frame!;
        Check(otherFrame.Seq==isolated.Seq && otherFrame.Balls.SequenceEqual(isolated.Balls),"second table unchanged");
        Console.WriteLine($"PASS live relay: authorized seats, stale/wrong-seat/spectator rejection, mid-shot spectator join and player reconnect, final frame {ends[0].Seq} identical on four sockets, second table isolated");
    }

    static async Task<RelayNotice> Read(ClientWebSocket socket,CancellationToken ct)
    {
        using var data=new MemoryStream();
        var buf=new byte[8192];
        while(true)
        {
            var part=await socket.ReceiveAsync(buf.AsMemory(),ct);
            Check(part.MessageType==WebSocketMessageType.Text,"text frame expected");
            data.Write(buf,0,part.Count);
            if(part.EndOfMessage) return JsonSerializer.Deserialize<RelayNotice>(data.ToArray(),Json)!;
        }
    }
    static ValueTask Send(ClientWebSocket socket,RelayAction action,CancellationToken ct)
        => socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(action,Json).AsMemory(),WebSocketMessageType.Text,true,ct);
}
