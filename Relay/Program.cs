using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using System.Threading.RateLimiting;
using Poolshark.Core;

var builder=WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole(o=>{o.TimestampFormat="yyyy-MM-ddTHH:mm:ss.fffZ";o.UseUtcTimestamp=true;});
builder.Logging.AddFilter("Microsoft.AspNetCore",LogLevel.Warning);
builder.WebHost.ConfigureKestrel(o=>o.Limits.MaxRequestBodySize=4096);
var secret=builder.Configuration["POOLSHARK_ADMIN_KEY"];
if(string.IsNullOrWhiteSpace(secret) || secret.Length<32)
    throw new InvalidOperationException("Set POOLSHARK_ADMIN_KEY to at least 32 characters.");
builder.Services.AddRateLimiter(o=>{ o.RejectionStatusCode=429; o.AddPolicy("lobby",ctx=>
    RateLimitPartition.GetFixedWindowLimiter(ctx.Request.Headers["CF-Connecting-IP"].FirstOrDefault()
        ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "local",_=>new()
        { PermitLimit=45, Window=TimeSpan.FromMinutes(1),QueueLimit=0 })); });
var app=builder.Build();
app.UseRateLimiter();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval=TimeSpan.FromSeconds(20) });
var rooms=new ConcurrentDictionary<string,Room>();
var directoryLock=new object();
var lobby=new Lobby(rooms,app.Lifetime.ApplicationStopping);
var telemetry=app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Poolshark.Relay");
var boot=Tokens.New(5);
app.Lifetime.ApplicationStarted.Register(()=>telemetry.LogInformation(
    "poolshark.relay_started boot={Boot} protocol={Protocol} diagnostics=1",boot,TableWire.Protocol));
app.Lifetime.ApplicationStopping.Register(()=>telemetry.LogInformation(
    "poolshark.relay_stopping boot={Boot} rooms={RoomCount}",boot,rooms.Count));
app.MapGet("/health",()=>Results.Ok(new { protocol=TableWire.Protocol }));
app.MapPost("/tables",(HttpContext ctx)=>
{
    if(!Tokens.Equal(ctx.Request.Headers.Authorization,"Bearer "+secret)) return Results.Unauthorized();
    lock(directoryLock)
    {
        if(rooms.Count>=32) return Results.StatusCode(503);
        var id=Tokens.New(8);
        var seats=new[]{Tokens.New(),Tokens.New()};
        var watch=Tokens.New();
        if(!rooms.TryAdd(id,new Room(seats,watch,app.Lifetime.ApplicationStopping))) return Results.StatusCode(503);
        return Results.Ok(new { table=id, playerOne=seats[0],playerTwo=seats[1],spectator=watch });
    }
});
app.MapGet("/lobby",()=>Results.Ok(lobby.List())).RequireRateLimiting("lobby");
app.MapPost("/lobby", (LobbyRequest input)=>lobby.Create(input)).RequireRateLimiting("lobby");
app.MapPost("/lobby/{id}/join", (string id,LobbyRequest input)=>lobby.Enter(id,input)).RequireRateLimiting("lobby");
app.MapGet("/tables/{id}/ws",async (HttpContext ctx,string id)=>
{
    if(!ctx.WebSockets.IsWebSocketRequest || !ctx.WebSockets.WebSocketRequestedProtocols.Contains(TableWire.Protocol))
    { ctx.Response.StatusCode=400; return; }
    if(!rooms.TryGetValue(id,out var room))
    {
        telemetry.LogInformation("poolshark.join_missing_room boot={Boot}",boot);
        ctx.Response.StatusCode=404; return;
    }
    var guest=room.Lookup(ctx.Request.Headers.Authorization);
    var role=guest?.Seat??room.Role(ctx.Request.Headers.Authorization);
    if(role==-2)
    {
        telemetry.LogInformation("poolshark.join_rejected boot={Boot} room={Room} reason=invalid_ticket",boot,room.LogId);
        ctx.Response.StatusCode=401; return;
    }
    bool resume=role>=0 && ctx.Request.Headers["X-Poolshark-Resume"]=="1";
    var peer=room.Join(role,guest?.GuestId,resume);
    if(peer is null)
    {
        telemetry.LogInformation("poolshark.join_rejected boot={Boot} room={Room} role={Role} reason=seat_busy_or_room_full",boot,room.LogId,role);
        ctx.Response.StatusCode=409; return;
    }
    var socketId=Tokens.New(5);
    var started=System.Diagnostics.Stopwatch.GetTimestamp();
    string reason="upgrade_failed";
    int? closeCode=null;
    bool accepted=false;
    try
    {
        using var ws=await ctx.WebSockets.AcceptWebSocketAsync(TableWire.Protocol);
        accepted=true;
        telemetry.LogInformation("poolshark.socket_open boot={Boot} room={Room} socket={Socket} role={Role}",boot,room.LogId,socketId,role);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted,app.Lifetime.ApplicationStopping,peer.Replaced.Token);
        var send=Send();
        var receive=Receive();
        var first=await Task.WhenAny(send,receive);
        closeCode=ws.CloseStatus is { } code?(int)code:null;
        reason=peer.Replaced.IsCancellationRequested?"seat_resumed":app.Lifetime.ApplicationStopping.IsCancellationRequested?"host_stopping":
            first.Exception?.GetBaseException() is WebSocketException socketError?$"websocket_{socketError.WebSocketErrorCode}":
            first.Exception?.GetBaseException() is JsonException?"bad_message":
            first.IsCanceled||ctx.RequestAborted.IsCancellationRequested?"request_aborted":
            closeCode.HasValue?"peer_close":first.IsFaulted?"unexpected_fault":
            first==receive?"receive_ended":"send_ended";
        stop.Cancel();
        ws.Abort();
        try { await Task.WhenAll(send,receive); }
        catch(Exception ex) when(ex is OperationCanceledException or WebSocketException or JsonException) {}
        async Task Send()
        {
            await Wire.Send(ws,new("welcome",role),stop.Token);
            await foreach(var msg in peer.Out.Reader.ReadAllAsync(stop.Token)) await Wire.Send(ws,msg,stop.Token);
        }
        async Task Receive()
        {
            var buffer=new byte[2048];
            while(!stop.IsCancellationRequested)
            {
                var frame=await ws.ReceiveAsync(buffer.AsMemory(),stop.Token);
                if(frame.MessageType!=WebSocketMessageType.Text || !frame.EndOfMessage) return;
                var action=JsonSerializer.Deserialize<RelayAction>(buffer.AsSpan(0,frame.Count),Wire.Json);
                if(action is null) return;
                room.Act(peer,action);
            }
        }
    }
    finally
    {
        room.Leave(peer);
        peer.Replaced.Dispose();
        telemetry.LogInformation(
            "poolshark.socket_end boot={Boot} room={Room} socket={Socket} role={Role} accepted={Accepted} reason={Reason} code={CloseCode} durationMs={DurationMs}",
            boot,room.LogId,socketId,role,accepted,reason,closeCode,(long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }
});
await app.RunAsync();

static class Tokens
{
    public static string New(int bytes=24) => Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes)).ToLowerInvariant();
    public static bool Equal(string? a,string b) => a is not null && CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(a),Encoding.UTF8.GetBytes(b));
}

static class Wire
{
    public static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    public static Task Send(WebSocket ws,RelayNotice msg,CancellationToken ct) =>
        ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(msg,Json),WebSocketMessageType.Text,true,ct);
}

sealed class Peer(int role,string? guestId)
{
    public int Role { get; }=role;
    public string? GuestId { get; }=guestId;
    public CancellationTokenSource Replaced { get; }=new();
    public long LastAction=long.MinValue;
    public long LastAim=long.MinValue;
    public Channel<RelayNotice> Out { get; }=Channel.CreateBounded<RelayNotice>(new BoundedChannelOptions(2)
    { SingleReader=true, FullMode=BoundedChannelFullMode.DropOldest });
}

sealed class Room
{
    private readonly Match match;
    private readonly List<Peer> peers=new();
    private readonly object gate=new();
    private readonly string[] seats;
    private readonly string watch;
    private readonly List<Guest> guests=new();
    private readonly CancellationTokenSource life;
    private DateTimeOffset lastSeen=DateTimeOffset.UtcNow;
    private bool retired;
    public string? Title { get; }
    public string LogId { get; }=Tokens.New(5);
    private long seq;
    private AimFrame? aim;
    private bool clockArmed;
    private TableFrame latest;
    public Room(string[] seats,string watch,CancellationToken cancellation,string? title=null,MatchOptions options=default)
    {
        this.seats=seats;this.watch=watch;Title=title; match=new(options);
        life=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        latest=TableWire.Capture(match,seq);
        _=Run(life.Token);
    }
    public int Role(string? authorization) => Tokens.Equal(authorization,"Bearer "+seats[0])?0:
        Tokens.Equal(authorization,"Bearer "+seats[1])?1:Tokens.Equal(authorization,"Bearer "+watch)?-1:-2;
    public Guest? Lookup(string? authorization)
    {
        lock(gate) return guests.FirstOrDefault(g=>Tokens.Equal(authorization,"Bearer "+g.Token));
    }
    public Guest? Claim(string name,bool spectate,CueStyle cue=CueStyle.Maple)
    {
        lock(gate)
        {
            if(Title is null || retired) return null;
            int seat=spectate?-1:!guests.Any(g=>g.Seat==0)?0:!guests.Any(g=>g.Seat==1)?1:-2;
            if(seat==-2 || guests.Count>=18) return null;
            var guest=new Guest(Guid.NewGuid().ToString("N"),name,Tokens.New(),seat,cue);
            guests.Add(guest);
            lastSeen=DateTimeOffset.UtcNow;
            Publish();
            return guest;
        }
    }
    public LobbyTable? Listing(string code)
    {
        lock(gate) return Title is null||retired?null:new(code,Title,
            guests.Count(g=>g.Seat>=0),peers.Count(p=>p.Role<0),match.Options);
    }
    public bool TryRetire()
    {
        lock(gate)
        {
            if(Title is null || peers.Count>0 || match.Table.Active ||
                DateTimeOffset.UtcNow-lastSeen<TimeSpan.FromMinutes(15)) return false;
            retired=true;
            life.Cancel();
            return true;
        }
    }
    public Peer? Join(int role,string? guestId=null,bool resume=false)
    {
        lock(gate)
        {
            if(retired) return null;
            if(role>=0 && peers.FirstOrDefault(p=>p.Role==role) is { } previous)
            {
                // The WebSocket route has already authenticated the ticket.
                // Remove old command authority before signalling its socket.
                if(!resume || previous.GuestId!=guestId) return null;
                peers.Remove(previous);
                if(aim?.Seat==role) aim=null;
                previous.Out.Writer.TryComplete();
                previous.Replaced.Cancel();
            }
            if(peers.Count>=18 || guestId is not null && peers.Any(p=>p.GuestId==guestId)) return null;
            var p=new Peer(role,guestId);
            peers.Add(p);
            if(peers.Any(x=>x.Role==0)&&peers.Any(x=>x.Role==1)) clockArmed=true;
            if(Title is null) p.Out.Writer.TryWrite(new("frame",Frame:latest)); else Publish();
            return p;
        }
    }
    public void Leave(Peer p)
    {
        lock(gate)
        {
            if(!peers.Remove(p)) return; // A stale socket cannot clear the replacement seat.
            if(aim?.Seat==p.Role) aim=null;
            p.Out.Writer.TryComplete();
            lastSeen=DateTimeOffset.UtcNow;
            if(Title is not null) Publish();
        }
    }
    public void Act(Peer p,RelayAction command)
    {
        lock(gate)
        {
            long now=Environment.TickCount64;
            if(command.Kind=="aim")
            {
                if(!peers.Contains(p)||p.Role<0||p.Role!=match.State.Shooter||command.Seq!=seq||!match.CanShoot||
                    !double.IsFinite(command.Angle)||command.Angle is <-Math.PI or >Math.PI||
                    !double.IsFinite(command.Speed)||command.Speed is <.05 or >5||
                    !double.IsFinite(command.Elevation)||command.Elevation is <0 or >Physics.MaxElevation||
                    !Enum.IsDefined(command.Cue)||(p.LastAim!=long.MinValue&&now-p.LastAim<95)) return;
                p.LastAim=now;
                var guestIndex=guests.FindIndex(g=>g.GuestId==p.GuestId);
                if(guestIndex>=0 && guests[guestIndex].Cue!=command.Cue)
                    guests[guestIndex]=guests[guestIndex] with {Cue=command.Cue};
                var next=new AimFrame(p.Role,command.Angle,command.Speed,command.Elevation,command.Cue);
                if(next!=aim) { aim=next; Publish(false); }
                return;
            }
            if(p.LastAction!=long.MinValue && now-p.LastAction<75) return;
            p.LastAction=now;
            if(!peers.Contains(p) || p.Role<0 || p.Role!=match.State.Shooter || command.Seq!=seq || match.Table.Active ||
                match.Options.ShotClockSeconds>0&&!clockArmed)
            { p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Spectator, wrong turn, active shot or stale frame.")); return; }
            bool accepted=command.Kind switch
            {
                "shoot"=>match.Shoot(command.Angle,command.Speed,new(command.X,command.Y),command.Call,command.CalledBall,command.CalledPocket,command.Push,command.Elevation),
                "take-push"=>match.DecidePush(false),
                "return-push"=>match.DecidePush(true),
                "place"=>match.PlaceCue(new(command.X,command.Y)),
                "rack" when match.State.Phase==EightBallPhase.Finished || match.Aborted=>Rerack(),
                _=>false
            };
            if(accepted) { aim=null; Publish(); }
            else p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Action not legal on this board."));
        }
    }
    private bool Rerack() { match.Rack();return true; }
    private void Publish(bool increment=true)
    {
        if(increment) ++seq;
        latest=TableWire.Capture(match,seq) with { Aim=aim,
            Clock=match.Options.ShotClockSeconds==0?null:new((int)Math.Ceiling(match.TimeLeft),
                match.Timeouts(0),match.Timeouts(1),match.LastTimedOutSeat,
                clockArmed&&!match.Table.Active&&!match.Aborted&&match.State.Phase!=EightBallPhase.Finished),
            Guests=Title is null?null:guests.Select(g=>
            new GuestPresence(g.GuestId,g.Name,g.Seat,peers.Any(p=>p.GuestId==g.GuestId),g.Cue)).ToArray() };
        var notice=new RelayNotice("frame",Frame:latest);
        foreach(var p in peers) p.Out.Writer.TryWrite(notice);
    }
    private async Task Run(CancellationToken stop)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(1.0/30));
        var clock=System.Diagnostics.Stopwatch.StartNew();
        double last=0,carry=0;
        try
        {
            while(await timer.WaitForNextTickAsync(stop))
            {
                var now=clock.Elapsed.TotalSeconds;
                double elapsed=now-last;
                carry+=Math.Clamp(elapsed,0,.15);
                last=now;
                lock(gate)
                {
                    if(match.Table.Active)
                    {
                        while(carry>=Practice.StepSeconds && match.Table.Active)
                        { match.Step();carry-=Practice.StepSeconds; }
                        Publish();
                    }
                    else if(clockArmed && match.Options.ShotClockSeconds>0)
                    {
                        int previous=(int)Math.Ceiling(match.TimeLeft);
                        if(match.AdvanceClock(elapsed)) { aim=null; Publish(); }
                        else if(previous!=(int)Math.Ceiling(match.TimeLeft)) Publish(false);
                    }
                    if(!match.Table.Active) carry=0;
                }
            }
        }
        catch(OperationCanceledException) when(stop.IsCancellationRequested) {}
    }
}








