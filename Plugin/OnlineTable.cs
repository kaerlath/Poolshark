using System.Net.WebSockets;
using System.Text.Json;
using Poolshark.Core;

namespace Poolshark;

internal sealed class OnlineTable : IDisposable
{
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    private static readonly HttpClient HeartbeatHttp=new(){Timeout=TimeSpan.FromSeconds(8)};
    private Link? link;
    private sealed class Link : IDisposable
    {
        public readonly ClientWebSocket Socket=new();
        public readonly CancellationTokenSource Stop=new();
        public readonly SemaphoreSlim Sending=new(1,1);
        public volatile TableFrame? Frame;
        public readonly PoolPlayback Playback=new();
        public volatile string Status="Connecting…";
        public volatile int Seat=-2;
        public volatile bool Owner;
        public volatile string? GuestId;
        public volatile int Rejected;
        public volatile bool HeartbeatSupported;
        public volatile bool Retryable=true;
        public long LastReceived;
        public GuestTicket? Redirect;
        public void Dispose()
        {
            Stop.Cancel();
            Socket.Abort();
            Socket.Dispose();
        }
    }
    public TableFrame? Frame => link?.Frame;
    public PoolPlayback? Playback => link?.Playback;
    public string Status { get; private set; }="Disconnected";
    public string ConnectionStatus => link?.Status ?? Status;
    public int Seat => link?.Seat ?? -2;
    public bool Owner => link?.Owner==true;
    public string? GuestId=>link?.GuestId;
    public GuestTicket? TakeRedirect() => link is { } current?Interlocked.Exchange(ref current.Redirect,null):null;
    public bool Connecting => link?.Status=="Connecting…";
    public int Rejected => link?.Rejected??0;
    public bool Connected => link is { } current&&!current.Stop.IsCancellationRequested&&current.Socket.State==WebSocketState.Open&&current.Seat!=-2;
    public bool CanRetry=>link is {Retryable:true}&&!Connected&&!Connecting;

    public void Connect(string url,string table,string token,bool resume=false,string? displayName=null,TableFrame? previousFrame=null)
    {
        Dispose();
        if(!Uri.TryCreate(url.Trim(),UriKind.Absolute,out var root) ||
           !(root.Scheme=="wss" || root.Scheme=="ws" && root.IsLoopback) ||
           root.UserInfo.Length>0 || root.Query.Length>0 || root.Fragment.Length>0 ||
           table.Length!=16 || !table.All(Uri.IsHexDigit) || token.Length!=48 || !token.All(Uri.IsHexDigit))
        {
            Status="Use wss:// (or local ws://), a table ID and your seat or spectator token.";
            return;
        }
        var endpoint=new Uri(root,root.AbsolutePath.TrimEnd('/')+"/tables/"+table.ToLowerInvariant()+"/ws");
        var current=new Link {Frame=previousFrame};
        link=current;
        current.Socket.Options.CollectHttpResponseDetails=true;
        current.Socket.Options.KeepAliveInterval=TimeSpan.FromSeconds(15);
        current.Socket.Options.KeepAliveTimeout=TimeSpan.FromSeconds(20);
        current.Socket.Options.SetRequestHeader("X-Poolshark-Rotation","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Darts","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Bowling33","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Poker","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Board","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Color-Match","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Mystery-Travel","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Guild","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Skyline-Trial","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Classics","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Wyrm-Adventure","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Quips","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Dominion","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Guild-Large","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Cards29","1");
        current.Socket.Options.SetRequestHeader("X-Poolshark-Flexible-Board","1");
        if(resume) current.Socket.Options.SetRequestHeader("X-Poolshark-Resume","1");
        if(displayName?.Trim() is {Length:>0 and <=64} name)
            current.Socket.Options.SetRequestHeader("X-Poolshark-Display",Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(name)));
        current.Socket.Options.AddSubProtocol(TableWire.Protocol);
        current.Socket.Options.SetRequestHeader("Authorization","Bearer "+token);
        _=Receive(current,endpoint,token);
    }

    private static async Task Receive(Link c,Uri endpoint,string token)
    {
        var ct=c.Stop.Token;
        using var connectionTimeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        connectionTimeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            await c.Socket.ConnectAsync(endpoint,connectionTimeout.Token);
            Interlocked.Exchange(ref c.LastReceived,Environment.TickCount64);
            _=Heartbeat(c,endpoint,token);
            byte[] buffer=new byte[131072];
            while(!ct.IsCancellationRequested)
            {
                int count=0;
                ValueWebSocketReceiveResult result;
                do
                {
                    if(count==buffer.Length) throw new WebSocketException("Frame exceeded the size limit.");
                    result=await c.Socket.ReceiveAsync(buffer.AsMemory(count),ct);
                    if(result.MessageType==WebSocketMessageType.Close) { c.Status="Disconnected. Reconnect to resync."; return; }
                    if(result.MessageType!=WebSocketMessageType.Text) throw new WebSocketException("Unexpected message.");
                    count+=result.Count;
                }while(!result.EndOfMessage);
                Interlocked.Exchange(ref c.LastReceived,Environment.TickCount64);
                var message=JsonSerializer.Deserialize<RelayNotice>(buffer.AsSpan(0,count),Json);
                if(message?.Kind=="welcome")
                {
                    c.Owner=message.CanEndTable;
                    c.HeartbeatSupported=message.HeartbeatSupported;
                    c.GuestId=message.GuestId;
                    c.Seat=message.Seat;
                    c.Status=message.Seat<0?"Spectating":$"Connected as Player {message.Seat+1}";
                }
                if(message?.Redirect is { } moved) Interlocked.Exchange(ref c.Redirect,moved);
                if(message?.CurrentOwner is bool owner)c.Owner=owner;
                if(message?.CurrentSeat is int changed) c.Seat=changed;
                if(message?.Frame is { Balls.Length:10 or 11 or 16 } frame&&!(message.Kind=="rejected"&&(frame.Poker is not null||frame.Board is not null)))
                {
                    if(frame is { Board:null, Poker:null, Bowling:null, Darts:null })
                        c.Playback.Receive(frame,Environment.TickCount64);
                    c.Frame=frame.Poker is { } poker?frame with {Poker=poker with {ReceivedAt=Environment.TickCount64}}:frame.Board?.Quips is { } quips?frame with {Board=frame.Board with {Quips=quips with {ReceivedAt=Environment.TickCount64}}}:frame.Board?.Dominion is { } dominion?frame with {Board=frame.Board with {Dominion=dominion with {ReceivedAt=Environment.TickCount64}}}:frame.Board?.BrightTrial is { } trial?frame with {Board=frame.Board with {BrightTrial=trial with {ReceivedAt=Environment.TickCount64}}}:frame;
                }
                if(message?.Error is string error) { c.Status=error; if(message.Kind=="rejected") c.Rejected++; }
                else if(message?.Kind=="frame" && c.Seat!=-2)
                    c.Status=c.Seat<0?"Spectating":$"Connected as Player {c.Seat+1}";
            }
        }
        catch(OperationCanceledException) { if(!ct.IsCancellationRequested) c.Status="Connect timed out."; }
        catch(Exception e) when(e is WebSocketException or HttpRequestException or JsonException or IOException or InvalidOperationException)
        { if(!ct.IsCancellationRequested) c.Status=c.Socket.HttpStatusCode switch
          {
              System.Net.HttpStatusCode.NotFound=>"Table expired or no longer exists (404). Create a new table.",
              System.Net.HttpStatusCode.Conflict=>"The seat is still connected or the table is full (409). Try Reconnect Player Seat.",
              System.Net.HttpStatusCode.Unauthorized=>"The relay rejected this ticket (401). Reconnect with your original player seat.",
              System.Net.HttpStatusCode.ServiceUnavailable=>"Relay host unavailable (503). Try again shortly.",
              System.Net.HttpStatusCode.BadRequest=>"The relay rejected the WebSocket upgrade (400). Check the plugin and relay versions.",
              _=>"Connection lost. Reconnect to your player seat."
          }; }
        finally
        {
            if(!ct.IsCancellationRequested&&c.Socket.HttpStatusCode is (System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.BadRequest))
                c.Retryable=false;
            c.Stop.Cancel();
            try{c.Socket.Abort();}catch(ObjectDisposedException){}
        }
    }

    public bool Send(RelayAction action)
    {
        var c=link;
        bool watchAction=action.Kind is "challenge" or "cancel-challenge" or "poker-sit" or "doubles-sit" or "board-sit";
        if(!Connected || c is null || (c.Seat<0)!=watchAction&&!((action.Kind is "board-restore" or "board-start" or "board-reopen")&&c.Owner) || !c.Sending.Wait(0)) return false;
        _=Transmit(c,action);
        return true;
    }

    public void LeaveWatcher()
    {
        var c=link;
        if(c is null) return;
        link=null; Status="Disconnected";
        _=Leave(c);
        static async Task Leave(Link c)
        {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(2));
            try
            {
                await c.Sending.WaitAsync(timeout.Token);
                try
                {
                    if(c.Socket.State==WebSocketState.Open)
                    {
                        var bytes=JsonSerializer.SerializeToUtf8Bytes(new RelayAction("leave-watch",0),Json);
                        await c.Socket.SendAsync(bytes.AsMemory(),WebSocketMessageType.Text,true,timeout.Token);
                        if(c.Socket.State==WebSocketState.Open)
                            await c.Socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"Left table",timeout.Token);
                    }
                }
                finally { c.Sending.Release(); }
            }
            catch(Exception e) when(e is WebSocketException or OperationCanceledException or InvalidOperationException) {}
            finally { c.Dispose(); }
        }
    }

    private static async Task Heartbeat(Link c,Uri endpoint,string token)
    {
        long lastHttp=0;
        try
        {
            while(!c.Stop.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(12),c.Stop.Token);
                if(!c.HeartbeatSupported||c.Seat==-2)continue;
                if(Environment.TickCount64-Interlocked.Read(ref c.LastReceived)>45000)
                {
                    c.Status="Relay stopped responding. Reconnecting…";
                    c.Socket.Abort();
                    return;
                }
                if(c.Sending.Wait(0))await Transmit(c,new("ping",0));
                // A proxied WebSocket may live beyond the edge request that
                // opened it. Periodically reach the relay through its Worker
                // so inactivity cannot silently expire an occupied host.
                if(Environment.TickCount64-lastHttp<30000)continue;
                lastHttp=Environment.TickCount64;
                var address=new UriBuilder(endpoint){Scheme=endpoint.Scheme=="wss"?"https":"http",Port=endpoint.IsDefaultPort?-1:endpoint.Port,
                    Path=endpoint.AbsolutePath[..^2]+"heartbeat"};
                using var request=new HttpRequestMessage(HttpMethod.Get,address.Uri);
                request.Headers.Authorization=new("Bearer",token);
                try
                {
                    using var response=await HeartbeatHttp.SendAsync(request,c.Stop.Token);
                    if(response.StatusCode==System.Net.HttpStatusCode.Conflict)
                    { c.Status="Relay seat disconnected. Reconnecting…";c.Socket.Abort();return; }
                    if(response.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Unauthorized)
                    { c.Retryable=false;c.Status="The relay no longer recognizes this table or ticket.";c.Socket.Abort();return; }
                }
                catch(HttpRequestException){}
                catch(OperationCanceledException) when(!c.Stop.IsCancellationRequested){}
            }
        }
        catch(OperationCanceledException){}
        catch(ObjectDisposedException){}
    }

    private static async Task Transmit(Link c,RelayAction action)
    {
        try
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(action,Json);
            await c.Socket.SendAsync(bytes.AsMemory(),WebSocketMessageType.Text,true,c.Stop.Token);
        }
        catch(Exception e) when(e is WebSocketException or OperationCanceledException or InvalidOperationException)
        { if(!c.Stop.IsCancellationRequested){c.Status="Could not send. Reconnecting…";c.Socket.Abort();} }
        finally { c.Sending.Release(); }
    }

    public void Dispose()
    {
        link?.Dispose();
        link=null;
        Status="Disconnected";
    }
}







