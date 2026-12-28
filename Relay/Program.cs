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
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval=TimeSpan.FromSeconds(20),KeepAliveTimeout=TimeSpan.FromSeconds(20) });
var rooms=new ConcurrentDictionary<string,Room>();
var directoryLock=new object();
var lobby=new Lobby(rooms,app.Lifetime.ApplicationStopping);
var tournaments=new Tournaments(rooms,app.Lifetime.ApplicationStopping);
_=tournaments.Run();
var telemetry=app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Poolshark.Relay");
var boot=Tokens.New(5);
app.Lifetime.ApplicationStarted.Register(()=>telemetry.LogInformation(
    "poolshark.relay_started boot={Boot} protocol={Protocol} diagnostics=1",boot,TableWire.Protocol));
app.Lifetime.ApplicationStopping.Register(()=>telemetry.LogInformation(
    "poolshark.relay_stopping boot={Boot} rooms={RoomCount}",boot,rooms.Count));
var releaseManifest=Path.Combine(AppContext.BaseDirectory,"Poolshark-release.json");
string releaseBuild="unknown";
if(File.Exists(releaseManifest))
{
    using var metadata=JsonDocument.Parse(File.ReadAllText(releaseManifest));
    releaseBuild=metadata.RootElement[0].GetProperty("AssemblyVersion").GetString()??"unknown";
}
app.MapGet("/health",()=>Results.Ok(new { protocol=TableWire.Protocol,build=releaseBuild }));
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
app.MapGet("/tournaments",()=>Results.Ok(tournaments.List())).RequireRateLimiting("lobby");
app.MapPost("/tournaments",(TournamentRequest input)=>tournaments.Create(input)).RequireRateLimiting("lobby");
app.MapPost("/tournaments/{id}/join",(string id,TournamentRequest input)=>tournaments.Enter(id,input)).RequireRateLimiting("lobby");
app.MapGet("/tournaments/{id}",(HttpContext ctx,string id)=>
{
    ctx.Response.Headers.CacheControl="private, no-store";
    return tournaments.Get(id,ctx.Request.Headers.Authorization);
}).RequireRateLimiting("lobby");
app.MapPost("/tournaments/{id}/cancel",(HttpContext ctx,string id)=>tournaments.Cancel(id,ctx.Request.Headers.Authorization)).RequireRateLimiting("lobby");
bool IsAdmin(HttpContext ctx) => Tokens.Equal(ctx.Request.Headers.Authorization,"Bearer "+secret);
app.MapGet("/admin/tables",(HttpContext ctx)=>
{
    ctx.Response.Headers.CacheControl="no-store";
    return IsAdmin(ctx)?Results.Ok(rooms.Select(pair=>pair.Value.AdminView(pair.Key)).Where(t=>t is not null).ToArray()):
        Results.Unauthorized();
});
app.MapDelete("/admin/tables/{id}",(HttpContext ctx,string id)=>
{
    ctx.Response.Headers.CacheControl="no-store";
    if(!IsAdmin(ctx)) return Results.Unauthorized();
    if(!rooms.TryGetValue(id,out var room) || !room.Close()) return Results.NotFound();
    rooms.TryRemove(id,out _);
    telemetry.LogInformation("poolshark.admin_table_closed boot={Boot} room={Room}",boot,room.LogId);
    return Results.Ok(new { closed=true });
});
app.MapDelete("/admin/tables/{id}/seats/{seat:int}",(HttpContext ctx,string id,int seat,bool? force)=>
{
    ctx.Response.Headers.CacheControl="no-store";
    if(!IsAdmin(ctx)) return Results.Unauthorized();
    if(!rooms.TryGetValue(id,out var room)) return Results.NotFound();
    var result=room.ReleaseSeat(seat,force==true);
    if(result==SeatRelease.Busy) return Results.Conflict(new { error="Seat is still connected. Use force only if the player is gone." });
    if(result==SeatRelease.PrivateRoom) return Results.Conflict(new { error="This private table has fixed tickets. Close the table instead." });
    if(result!=SeatRelease.Released) return Results.NotFound();
    telemetry.LogInformation("poolshark.admin_seat_released boot={Boot} room={Room} role={Role} force={Force}",boot,room.LogId,seat,force==true);
    return Results.Ok(new { released=true });
});
app.MapPost("/lobby/{id}/end",(HttpContext ctx,string id)=>
{
    ctx.Response.Headers.CacheControl="no-store";
    if(!rooms.TryGetValue(id,out var room)) return Results.NotFound();
    var closed=room.CloseAsOwner(ctx.Request.Headers.Authorization);
    if(closed==OwnerClosure.Missing) return Results.NotFound();
    if(closed==OwnerClosure.Denied) return Results.StatusCode(403);
    rooms.TryRemove(id,out _);
    telemetry.LogInformation("poolshark.owner_table_closed boot={Boot} room={Room}",boot,room.LogId);
    return Results.Ok(new { closed=true });
}).RequireRateLimiting("lobby");
app.MapGet("/tables/{id}/heartbeat",(HttpContext ctx,string id)=>
{
    if(!rooms.TryGetValue(id,out var room))return Results.NotFound();
    var guest=room.Lookup(ctx.Request.Headers.Authorization);
    int role=guest?.Seat??room.Role(ctx.Request.Headers.Authorization);
    if(role==-2)return Results.Unauthorized();
    return room.HasConnection(role,guest?.GuestId)?Results.NoContent():Results.Conflict();
});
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
    bool resume=ctx.Request.Headers["X-Poolshark-Resume"]=="1";
    var peer=room.Join(role,guest?.GuestId,resume,Room.DisplayName(ctx.Request.Headers["X-Poolshark-Display"]),
        ctx.Request.Headers["X-Poolshark-Rotation"]=="1",ctx.Request.Headers["X-Poolshark-Darts"]=="1",ctx.Request.Headers["X-Poolshark-Bowling33"]=="1",ctx.Request.Headers["X-Poolshark-Poker"]=="1",ctx.Request.Headers["X-Poolshark-Board"]=="1",ctx.Request.Headers["X-Poolshark-Color-Match"]=="1",ctx.Request.Headers["X-Poolshark-Mystery-Travel"]=="1",ctx.Request.Headers["X-Poolshark-Guild"]=="1",ctx.Request.Headers["X-Poolshark-Skyline-Trial"]=="1",ctx.Request.Headers["X-Poolshark-Classics"]=="1",ctx.Request.Headers["X-Poolshark-Wyrm-Adventure"]=="1",ctx.Request.Headers["X-Poolshark-Quips"]=="1",ctx.Request.Headers["X-Poolshark-Dominion"]=="1",ctx.Request.Headers["X-Poolshark-Guild-Large"]=="1",ctx.Request.Headers["X-Poolshark-Flexible-Board"]=="1",ctx.Request.Headers["X-Poolshark-Cards29"]=="1");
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
        reason=peer.Replaced.IsCancellationRequested?peer.EndReason:app.Lifetime.ApplicationStopping.IsCancellationRequested?"host_stopping":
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
            await Wire.Send(ws,new("welcome",role,CanEndTable:guest?.Owner==true,GuestId:guest?.GuestId,HeartbeatSupported:true),stop.Token);
            await foreach(var msg in peer.Out.Reader.ReadAllAsync(stop.Token)) await Wire.Send(ws,msg,stop.Token);
        }
        async Task Receive()
        {
            var buffer=new byte[16384];
            while(!stop.IsCancellationRequested)
            {
                int count=0;
                ValueWebSocketReceiveResult frame;
                do
                {
                    if(count==buffer.Length)throw new WebSocketException("Action exceeded the size limit.");
                    frame=await ws.ReceiveAsync(buffer.AsMemory(count),stop.Token);
                    if(frame.MessageType!=WebSocketMessageType.Text)return;
                    count+=frame.Count;
                }while(!frame.EndOfMessage);
                var action=JsonSerializer.Deserialize<RelayAction>(buffer.AsSpan(0,count),Wire.Json);
                if(action is null)return;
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
    public string PresenceId { get; }=Guid.NewGuid().ToString("N");
    public string? DisplayName { get; init; }
    public int Role { get; set; }=role;
    public bool RotationAware { get; init; }
    public string? GuestId { get; }=guestId;
    public CancellationTokenSource Replaced { get; }=new();
    public string EndReason { get; set; }="seat_resumed";
    public long LastAction=long.MinValue;
    public long LastAim=long.MinValue;
    public long LastHeartbeat=long.MinValue;
    public Channel<RelayNotice> Out { get; }=Channel.CreateBounded<RelayNotice>(new BoundedChannelOptions(2)
    { SingleReader=true, FullMode=BoundedChannelFullMode.DropOldest });
}

sealed partial class Room
{
    private readonly Match match;
    private readonly DartLeg? darts;
    private readonly List<DartThrow> dartVisit=[];
    private ScoredDart? lastDart;
    private bool nextDartVisit;
    private long dartNumber, lastDartAt;
    private string? dartResultHome,dartResultAway;
    private BoardGame? boardGame;
    private bool boardStarted;
    private int? boardActualSeats;
    public bool FlexibleBoardLobby=>match.Options.FlexibleBoardLobby;
    private int BoardCapacity=>match.Options.SeatsRequired;
    private bool BoardRecruiting=>FlexibleBoardLobby&&!boardStarted;
    private int ConnectedBoardPlayers=>guests.Count(g=>g.Seat>=0&&peers.Any(p=>p.GuestId==g.GuestId&&p.Role==g.Seat));
    private MatchOptions RoomOptions=>boardActualSeats is int count?match.Options with {BoardSeats=count}:match.Options;
    private readonly BoardGame.TrialQuestionDeck trialDeck=new();
    private long guildBidDeadline;
    public bool IsBoard=>boardGame is not null;
    public bool IsDominion=>match.Options.BoardGame==BoardGameKind.Dominion;
    public bool IsQuips=>match.Options.BoardGame==BoardGameKind.Quips;
    public bool IsColorMatch=>match.Options.BoardGame==BoardGameKind.ColorMatch;
    public bool IsWyrmAdventure=>match.Options.BoardGame==BoardGameKind.Wyrms;
    public bool IsClassicGames=>match.Options.BoardGame is { } board&&BoardGame.IsNewClassic(board);
    public bool IsBrightTrial=>match.Options.BoardGame==BoardGameKind.BrightTrial;
    public bool IsSkylineTrial=>match.Options.BoardGame is BoardGameKind.Skyline or BoardGameKind.BrightTrial;
    public bool IsGuildLarge=>IsGuild&&SeatCount>4;
    public bool IsGuild=>match.Options.BoardGame==BoardGameKind.Guild;
    public bool IsMystery=>match.Options.BoardGame==BoardGameKind.Mystery;
    private long evidenceDeadline;
    private bool BoardWaiting=>boardGame is not null&&!boardGame.Finished&&(!boardStarted||
        (IsMystery?!boardGame.AwaitingCaseResponse&&!peers.Any(p=>p.Role==boardGame.ActionSeat):
            Enumerable.Range(0,SeatCount).Any(i=>boardGame.Active(i)&&!peers.Any(p=>p.Role==i))));
    private readonly Holdem? poker;
    private readonly Dictionary<int,ComputerSkill> onlinePokerBots=[];
    private bool pokerRetired;
    private readonly Dictionary<string,GuestTicket> pokerRedirects=[];
    private readonly Dictionary<int,long> pokerAway=[];
    private long pokerDeadline,pokerNextDeal;
    public bool IsPoker=>poker is not null;
    private BowlingMatch? bowling;
    private BowlingReplay? bowlReplay;
    private float bowlCenter=BowlingRelease.NextCenter(.5f,Random.Shared);
    private long bowlNumber,bowlStart;
    public bool IsBowling=>bowling is not null;
    private bool BowlMoving=>bowlReplay is not null;
    public bool IsDarts=>darts is not null;
    public bool IsEuchre=>match.Options.BoardGame==BoardGameKind.Euchre;
    public bool RequiresTricks=>match.Options.BoardGame is {} k&&BoardGame.TrickGame(k);
    public bool RequiresCards=>match.Options.RequiresCards;
    public bool RequiresPoolUpdate=>match.Options.RequiresPoolUpdate;
    private bool IsPool=>!IsBoard&&!IsPoker&&!IsBowling&&!IsDarts;
    private readonly List<Peer> peers=new();
    private readonly object gate=new();
    private readonly string[] seats;
    private readonly string watch;
    private readonly List<Guest> guests=new();
    private readonly string?[] privateLabels=new string?[2];
    private readonly CancellationTokenSource life;
    private DateTimeOffset lastSeen=DateTimeOffset.UtcNow;
    private bool retired;
    public string? Title { get; }
    public string LogId { get; }=Tokens.New(5);
    private long seq;
    private AimFrame? aim;
    private bool clockArmed;
    private bool awaitingReplacement;
    private int rack=1, breaker, movingSeat;
    private int? movingCallBall,movingCallPocket;
    private bool scored;
    private readonly bool tournament;
    private readonly Queue<MatchFeedEntry> feed=new();
    private readonly int[] wins=new int[2], nextSeats=[0,1];
    private readonly HashSet<int> readySeats=[];
    private readonly List<string> challenges=[];
    private readonly Dictionary<string,SessionParticipant> standings=[];
    private bool rotated;
    private string? rotatedFrom, rotatedTo;
    private bool WinnerStays=>Title is not null&&!tournament&&match.Options.WinnerStays;
    private int ConnectionLimit=>tournament&&IsPoker?128:18;
    private int SeatCount=>boardActualSeats??match.Options.SeatsRequired;
    private int? Winner=>bowling is not null?bowling.Winner:darts is null?match.State.Winner:darts.Winner;
    private bool Finished=>boardGame?.Finished??(bowling is not null?bowling.Complete:darts is null?match.Aborted||match.State.Phase==EightBallPhase.Finished:darts.Winner is not null);
    private bool AllConnected=>Enumerable.Range(0,SeatCount).All(i=>peers.Any(p=>p.Role==i));
    private bool CanChangeDoublesSeats=>Title is not null&&match.Options.Doubles&&!tournament;
    private bool Waiting=>awaitingReplacement ||
        match.Options.PartyPool&&!Finished&&Enumerable.Range(0,SeatCount).Any(i=>!match.State.Eliminated(i)&&!peers.Any(p=>p.Role==i)) ||
        (match.Options.Doubles||tournament||WinnerStays||IsDarts||IsBowling||match.Options.Game==GameKind.TenBall)&&!AllConnected;
    private bool ClockRunning=>clockArmed&&!Waiting&&!match.Table.Active&&!Finished;
    private int ShooterSeat=>bowling?.Shooter??darts?.Shooter??(match.Table.Active?movingSeat:nextSeats[match.State.Shooter]);
    private void AdvancePartner(int seat) { if(match.Options.Doubles) nextSeats[seat%2]=seat^2; }
    private TableFrame latest;
    public Room(string[] seats,string watch,CancellationToken cancellation,string? title=null,MatchOptions options=default,bool tournament=false)
    {
        this.seats=seats;this.watch=watch;Title=title; this.tournament=tournament; match=new(options);
        if(options.PartyPool)nextSeats=Enumerable.Range(0,SeatCount).ToArray();
        breaker=options.Breaker(rack); match.Rack(breaker);
        if(options.Darts is not null) { darts=new(); darts.Reset(breaker); }
        if(options.Bowling is { } format)
        {
            breaker=options.Break==BreakChoice.Random?System.Security.Cryptography.RandomNumberGenerator.GetInt32(SeatCount):breaker;
            bowling=new(format,breaker,options.LaneMode);
        }
        if(options.Poker is not null)poker=new(options.Variant);
        if(options.BoardGame is { } board)boardGame=CreateBoardGame(SeatCount);
        life=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        latest=TableWire.Capture(match,seq) with {Statistics=IsPool?[..match.Statistics]:null};
        if(!IsDarts&&(!IsBoard||IsMystery||IsGuild||IsQuips||IsDominion||IsBrightTrial)) _=Run(life.Token);
    }
    public int Role(string? authorization) => Tokens.Equal(authorization,"Bearer "+seats[0])?0:
        Tokens.Equal(authorization,"Bearer "+seats[1])?1:Tokens.Equal(authorization,"Bearer "+watch)?-1:-2;
    public Guest? Lookup(string? authorization)
    {
        lock(gate) return guests.FirstOrDefault(g=>Tokens.Equal(authorization,"Bearer "+g.Token));
    }
    public (int? Winner,bool Retry) TournamentOutcome
    {
        get { lock(gate) return (Winner,retired||match.Aborted||IsBowling&&Finished&&Winner is null); }
    }
    public Guest ReserveTournamentSeat(string name,int seat)
    {
        lock(gate)
        {
            if(!tournament||seat is not (0 or 1)||guests.Any(g=>g.Seat==seat)) throw new InvalidOperationException();
            var guest=new Guest(Guid.NewGuid().ToString("N"),name,Tokens.New(),seat,CueStyle.Maple);
            guests.Add(guest); Publish(); return guest;
        }
    }
    public Guest? Claim(string name,bool spectate,CueStyle cue=CueStyle.Maple,bool owner=false,int? team=null,bool rotationAware=false)
    {
        lock(gate)
        {
            if(Title is null || retired || pokerRetired || tournament&&!spectate) return null;
            if(FlexibleBoardLobby&&boardStarted&&!Finished&&!spectate)return null;
            if(WinnerStays&&!spectate&&!owner&&!rotationAware) return null;
            if(!spectate&&!owner&&match.Options.TeamPlay&&team is not (0 or 1)) return null;
            int seat=spectate?-1:Enumerable.Range(0,SeatCount).Where(i=>!match.Options.TeamPlay||team is null||i%2==team)
                .FirstOrDefault(i=>!guests.Any(g=>g.Seat==i)&&(poker is null||OpenPokerSeat(i)),-2);
            if(seat==-2||spectate&&peers.Count(p=>p.Role<0)>=ConnectionLimit-SeatCount) return null;
            // Keep prior participant tickets and scores, without exhausting seats
            // when unrelated spectators leave to watch other rooms.
            if(guests.Count>=128)
            {
                int discard=guests.FindIndex(g=>g.Seat<0&&!g.Owner&&!standings.ContainsKey(g.GuestId)&&!peers.Any(p=>p.GuestId==g.GuestId));
                if(discard<0) return null;
                guests.RemoveAt(discard);
            }
            var guest=new Guest(Guid.NewGuid().ToString("N"),name,Tokens.New(),seat,cue,owner && seat==0 && guests.Count==0);
            if(seat>=0&&poker is not null&&!SeatPokerHuman(seat,name))return null;
            guests.Add(guest);
            if(seat>=0&&IsPoker)pokerAway[seat]=Environment.TickCount64;
            lastSeen=DateTimeOffset.UtcNow;
            Publish();
            return guest;
        }
    }
    public LobbyTable? Listing(string code)
    {
        lock(gate) return Title is null||retired||pokerRetired?null:new(code,Title,
            guests.Count(g=>g.Seat>=0),peers.Count(p=>p.Role<0),RoomOptions,
            match.Options.TeamPlay?[guests.Count(g=>g.Seat>=0&&g.Seat%2==0),guests.Count(g=>g.Seat>=0&&g.Seat%2==1)]:null,tournament,FlexibleBoardLobby?BoardRecruiting||Finished&&guests.Count(g=>g.Seat>=0)<SeatCount:null,FlexibleBoardLobby?BoardCapacity:null);
    }
    public bool TryRetire()
    {
        lock(gate)
        {
            if(Title is null || tournament&&Winner is null || peers.Count>0 || match.Table.Active ||
                DateTimeOffset.UtcNow-lastSeen<TimeSpan.FromMinutes(15)) return false;
            retired=true;
            life.Cancel();
            return true;
        }
    }
    public AdminTable? AdminView(string code)
    {
        lock(gate)
        {
            if(retired) return null;
            var players=Enumerable.Range(0,SeatCount).Select(seat=>
            {
                var person=guests.FirstOrDefault(g=>g.Seat==seat);
                return new AdminSeat(seat,person?.Name,Title is null || person is not null,peers.Any(p=>p.Role==seat));
            }).ToArray();
            return new(code,Title??"Private table",Title is not null,match.Options,IsBowling?(Finished?"Finished":"Ten-pin"):IsDarts?(Finished?"Finished":"501"):match.State.Phase.ToString(),BowlMoving||match.Table.Active,
                players,peers.Count(p=>p.Role<0));
        }
    }

    public SeatRelease ReleaseSeat(int seat,bool force)
    {
        lock(gate)
        {
            if(retired || seat<0 || seat>=SeatCount) return SeatRelease.Missing;
            if(Title is null||tournament||IsBoard) return SeatRelease.PrivateRoom;
            var index=guests.FindIndex(g=>g.Seat==seat);
            if(index<0) return SeatRelease.Missing;
            var socket=peers.FirstOrDefault(p=>p.Role==seat);
            if(socket is not null && !force) return SeatRelease.Busy;
            guests.RemoveAt(index);
            if(poker is not null){if(!onlinePokerBots.ContainsKey(seat))poker.Leave(seat);pokerAway.Remove(seat);ArmPoker();}
            readySeats.Remove(seat);
            if(socket is not null) RemoveSocket(socket,"admin_seat_removed");
            if(aim?.Seat==seat) aim=null;
            clockArmed=false; awaitingReplacement=true;
            lastSeen=DateTimeOffset.UtcNow;
            Publish();
            return SeatRelease.Released;
        }
    }

    public OwnerClosure CloseAsOwner(string? authorization)
    {
        lock(gate)
        {
            if(retired) return OwnerClosure.Missing;
            if(!guests.Any(g=>g.Owner && Tokens.Equal(authorization,"Bearer "+g.Token))) return OwnerClosure.Denied;
            return Close()?OwnerClosure.Closed:OwnerClosure.Missing;
        }
    }

    public bool Close()
    {
        lock(gate)
        {
            if(retired) return false;
            retired=true;
            aim=null;
            foreach(var p in peers.ToArray()) RemoveSocket(p,"admin_table_closed");
            guests.Clear();
            life.Cancel();
            return true;
        }
    }

    private void RemoveSocket(Peer p,string reason)
    {
        peers.Remove(p);
        p.EndReason=reason;
        p.Out.Writer.TryComplete();
        p.Replaced.Cancel();
    }

    public static string? DisplayName(string? encoded)
    {
        if(encoded is not {Length:>0 and <=352}) return null;
        try
        {
            var name=new UTF8Encoding(false,true).GetString(Convert.FromBase64String(encoded)).Trim();
            return name is {Length:>0 and <=64}&&!name.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)?name:null;
        }
        catch(ArgumentException) { return null; }
        catch(FormatException) { return null; }
    }
    public Peer? Join(int role,string? guestId=null,bool resume=false,string? displayName=null,bool rotationAware=false,bool dartsAware=false,bool bowlingAware=false,bool pokerAware=false,bool boardAware=false,bool colorMatchAware=false,bool mysteryAware=false,bool guildAware=false,bool skylineTrialAware=false,bool classicAware=false,bool wyrmAdventureAware=false,bool quipsAware=false,bool dominionAware=false,bool guildLargeAware=false,bool flexibleBoardAware=false,bool cardsAware=false)
    {
        lock(gate)
        {
            if(retired || RequiresCards&&!cardsAware || FlexibleBoardLobby&&!flexibleBoardAware || IsDominion&&!dominionAware || IsQuips&&!quipsAware || IsWyrmAdventure&&!wyrmAdventureAware || IsClassicGames&&!classicAware || IsSkylineTrial&&!skylineTrialAware || IsGuildLarge&&!guildLargeAware || IsGuild&&!guildAware || IsMystery&&!mysteryAware || IsColorMatch&&!colorMatchAware || IsBoard&&!boardAware || IsPoker&&!pokerAware || IsBowling&&!bowlingAware || IsDarts&&!dartsAware || WinnerStays&&role>=0&&(guestId is null||!rotationAware) ||
                guestId is not null && !guests.Any(g=>g.GuestId==guestId && g.Seat==role)) return null;
            if(role>=0 && peers.FirstOrDefault(p=>p.Role==role) is { } previous)
            {
                // The WebSocket route has already authenticated the ticket.
                // Remove old command authority before signalling its socket.
                if(!resume || previous.GuestId!=guestId) return null;
                if(aim?.Seat==role) aim=null;
                RemoveSocket(previous,"seat_resumed");
            }
            if(role<0&&guestId is not null&&peers.FirstOrDefault(p=>p.GuestId==guestId) is { } oldWatcher)
            {
                if(!resume) return null;
                RemoveSocket(oldWatcher,"seat_resumed");
            }
            if(role<0&&peers.Count(p=>p.Role<0)>=ConnectionLimit-SeatCount) return null;
            if(peers.Count>=ConnectionLimit || guestId is not null && peers.Any(p=>p.GuestId==guestId)) return null;
            var p=new Peer(role,guestId){DisplayName=Title is null?displayName:null,RotationAware=rotationAware};
            peers.Add(p);
            if(IsPoker&&role>=0)pokerAway.Remove(role);
            if(Title is null&&role is 0 or 1&&displayName is not null) privateLabels[role]=displayName;
            if(AllConnected) {clockArmed=true;awaitingReplacement=false;if(!FlexibleBoardLobby)boardStarted=true;}
            if(guestId is not null&&pokerRedirects.TryGetValue(guestId,out var moved))p.Out.Writer.TryWrite(new("redirect",Redirect:moved));
            if(Title is null&&displayName is null) p.Out.Writer.TryWrite(new("frame",Frame:latest)); else Publish(Title is not null);
            return p;
        }
    }
    public bool HasConnection(int role,string? guestId)
    {
        lock(gate)return !retired&&peers.Any(p=>p.Role==role&&p.GuestId==guestId);
    }

    public void Leave(Peer p)
    {
        lock(gate)
        {
            if(!peers.Remove(p)) return; // A stale socket cannot clear the replacement seat.
            if(p.GuestId is { } guestId) challenges.Remove(guestId);
            if(IsPoker&&p.Role>=0)pokerAway[p.Role]=Environment.TickCount64;
            readySeats.Remove(p.Role);
            if(aim?.Seat==p.Role) aim=null;
            p.Out.Writer.TryComplete();
            lastSeen=DateTimeOffset.UtcNow;
            if(Title is not null||p.DisplayName is not null) Publish(Title is not null);
        }
    }
    public void Act(Peer p,RelayAction command)
    {
        lock(gate)
        {
            long now=Environment.TickCount64;
            if(command.Kind=="ping")
            {
                if(peers.Contains(p)&&(p.LastHeartbeat==long.MinValue||now-p.LastHeartbeat>=8000))
                {
                    p.LastHeartbeat=now;
                    p.Out.Writer.TryWrite(NoticeFor(p));
                }
                return;
            }
            if(command.Kind=="aim")
            {
                if(IsBoard||IsBowling||IsDarts||!peers.Contains(p)||p.Role<0||p.Role!=ShooterSeat||command.Seq!=seq||!match.CanShoot||Waiting||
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
            if(command.Kind=="leave-watch")
            {
                if(peers.Contains(p)&&Finished&&rotatedTo is not null&&p.GuestId==rotatedTo)
                    UndoRotation(p);
                if(peers.Contains(p)&&p.Role<0)
                {
                    if(p.GuestId is { } id) challenges.Remove(id);
                    RemoveSocket(p,"spectator_left");
                    lastSeen=DateTimeOffset.UtcNow;
                    Publish(Title is not null);
                }
                return;
            }
            if(p.LastAction!=long.MinValue && now-p.LastAction<75) return;
            p.LastAction=now;
            if(command.Kind is "challenge" or "cancel-challenge")
            {
                if(WinnerStays&&p.RotationAware&&p.Role<0&&peers.Contains(p)&&p.GuestId is { } id)
                {
                    if(command.Kind=="cancel-challenge") challenges.Remove(id);
                    else if(!challenges.Contains(id)) challenges.Add(id);
                    Publish();
                }
                return;
            }
            if(poker is not null)
            {
                if(!peers.Contains(p)||p.GuestId is null||command.Seq!=seq||pokerRedirects.ContainsKey(p.GuestId))return;
                if(command.Kind=="poker-sit"&&p.Role<0&&!tournament&&!pokerRetired)
                {
                    int index=guests.FindIndex(g=>g.GuestId==p.GuestId);
                    int open=command.Poker is { } request?request.Target:Enumerable.Range(0,SeatCount).FirstOrDefault(OpenPokerSeat,-1);
                    if(open<0||open>=SeatCount||!OpenPokerSeat(open))return;
                    if(index>=0&&open>=0&&SeatPokerHuman(open,guests[index].Name))
                    {guests[index]=guests[index] with {Seat=open};p.Role=open;Publish();}
                    return;
                }
                if(p.Role<0)return;
                int seat=p.Role;
                if(command.Kind=="poker-leave"&&!tournament)
                {
                    if(!onlinePokerBots.ContainsKey(seat))poker.Leave(seat);pokerAway.Remove(seat);
                    int guestIndex=guests.FindIndex(g=>g.GuestId==p.GuestId);
                    if(guestIndex>=0)guests[guestIndex]=guests[guestIndex] with {Seat=-1};
                    p.Role=-1;ArmPoker();Publish();
                }
                else if(command.Kind=="poker-refill"&&!tournament&&poker.Refill(seat))Publish();
                else if(command.Kind=="poker-act"&&command.Poker is { } move&&!onlinePokerBots.ContainsKey(seat)&&poker.Act(seat,move.Move,move.Target))
                {Note($"{Name(seat)}: {move.Move}"+(move.Move==PokerMove.RaiseTo?$" {move.Target}":""));ArmPoker();Publish();}
                else p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Poker action is no longer legal."));
                return;
            }
            if(command.Kind is "ready-rack" or "unready-rack")
            {
                // Presence changes the frame sequence, but not the completed rack being accepted.
                if(!tournament&&peers.Contains(p)&&p.Role>=0&&p.Role<SeatCount&&Finished&&command.Seq==rack)
                {
                    if(command.Kind=="ready-rack") readySeats.Add(p.Role); else readySeats.Remove(p.Role);
                    if(readySeats.Count==SeatCount&&AllConnected) Rerack();
                    Publish();
                }
                else p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:IsBoard?"Ready up after the current game ends.":"Ready up after the current rack ends."));
                return;
            }
            if(command.Kind is "board-start" or "board-reopen"){ChangeBoardLobby(p,command);return;}
            if(command.Kind=="board-restore"){RestoreBoardSeat(p,command);return;}
            if(command.Kind is "board-stand" or "board-sit")
            {
                ChangeBoardSeat(p,command);
                return;
            }
            if(boardGame is not null)
            {
                string error="Wait for the board game to start or for your turn.";
                int actionSeat=boardGame.ActionSeat;
                bool bidding=boardGame.GuildAuctionActive;
                if(peers.Contains(p)&&p.Role>=0&&boardStarted&&(command.Board?.Kind=="concede"||!BoardWaiting)&&
                    (command.Seq==seq||command.Board?.Kind=="concede"||IsQuips&&command.Board?.Kind=="quip-submit")&&command.Kind=="board-act"&&
                    command.Board is { } move&&boardGame.Apply(p.Role,move,out error))
                {
                    if(IsMystery&&move.Kind!="concede")evidenceDeadline=now+20000;
                    if(boardGame.GuildAuctionActive&&(!bidding||actionSeat!=boardGame.ActionSeat))guildBidDeadline=now+20_000;
                    Note(boardGame.View(-1).Message);
                    Publish();
                }
                else if(peers.Contains(p))p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:error));
                return;
            }
            if(command.Kind is "doubles-stand" or "doubles-sit")
            {
                ChangeDoublesSeat(p,command);
                return;
            }
            if(command.Kind=="forfeit"&&tournament)
            {
                if(peers.Contains(p)&&p.Role is 0 or 1&&command.Seq==seq&&(bowling is not null?!BowlMoving&&bowling.Forfeit(p.Role):darts?.Forfeit(p.Role)??match.Forfeit(p.Role)))
                { aim=null; Note($"{Name(p.Role)} forfeited."); Publish(); }
                else p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Forfeit is only available between shots."));
                return;
            }
            if(bowling is not null)
            {
                if(command.Kind=="bowl"&&peers.Contains(p)&&p.Role==ShooterSeat&&!Waiting&&!Finished&&!BowlMoving&&command.Seq==seq&&command.Bowl is {Valid:true} input)
                {
                    var release=BowlingRelease.Resolve(input.Target,input.Marker,input.Reverse.HasValue?bowlCenter:.5f,input.Reverse==true);
                    var shot=new ComputerBowl(input.Board,release.Target,input.Hook,input.Power,input.Ball,match.Options.Oil,Convert.ToHexString(bowling.Wear),input.Spin,input.Skin);
                    bowlCenter=BowlingRelease.NextCenter(bowlCenter,Random.Shared);
                    var result=shot.Release(bowling.Standing);
                    bowling.Track(result);
                    bowlStart=Environment.TickCount64;
                    bowlReplay=new(++bowlNumber,p.Role,bowling.Standing,shot,result.Fallen,(int)Math.Ceiling((result.Frames.Length-1)*BowlingLane.ReplayStep*1000)+950,0);
                    Publish();
                }
                else p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Bowl rejected. Wait for your turn or check your release."));
                return;
            }
            if(darts is not null)
            {
                if(command.Kind=="dart-throw"&&peers.Contains(p)&&p.Role>=0&&p.Role==darts.Shooter&&!Waiting&&!Finished&&command.Seq==seq&&
                    (dartNumber==0||now-lastDartAt>=180)&&command.Dart is { } input&&
                    DartFlick.TryThrow(input,match.Options.Darts!.Value,(ulong)Random.Shared.NextInt64(),out var thrown))
                {
                    if(nextDartVisit) { dartVisit.Clear(); nextDartVisit=false; }
                    dartVisit.Add(thrown); lastDart=darts.Throw(thrown.Landing);
                    ++dartNumber; lastDartAt=now;
                    if(lastDart is { } scored)
                    {
                        Note($"{Name(p.Role)} threw {scored.Hit.Label} ({scored.Hit.Points})."+(scored.Result==DartVisitResult.Bust?" Bust.":""));
                        nextDartVisit=scored.Result is DartVisitResult.Bust or DartVisitResult.TurnEnded;
                    }
                    Publish();
                }
                else p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Throw rejected. Wait for your turn or check the flick."));
                return;
            }
            if(!peers.Contains(p) || p.Role<0 || p.Role!=ShooterSeat || command.Seq!=seq || match.Table.Active || Waiting ||
                match.Options.ShotClockSeconds>0&&!clockArmed)
            { p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Spectator, wrong turn, active shot or stale frame.")); return; }
            bool missedCall=match.State.MissedCallChoice;
            bool accepted=command.Kind switch
            {
                "shoot"=>match.Shoot(command.Angle,command.Speed,new(command.X,command.Y),command.Call,command.CalledBall,command.CalledPocket,command.Push,command.Elevation,physicalSeat:p.Role),
                "take-push"=>match.DecidePush(false),
                "return-push"=>match.DecidePush(true),
                "place"=>match.PlaceCue(new(command.X,command.Y)),
                "rack" when Title is null && Finished=>Rerack(),
                _=>false
            };
            if(accepted)
            {
                if(command.Kind=="shoot")
                {
                    movingSeat=p.Role; AdvancePartner(p.Role);
                    bool breaking=match.State.Phase==EightBallPhase.Break;
                    movingCallBall=breaking||command.Push?null:command.CalledBall;
                    movingCallPocket=breaking||command.Push?null:command.CalledPocket;
                    if(breaking) Note($"{Name(p.Role)} broke.");
                }
                else if(command.Kind=="take-push") Note(missedCall?$"{Name(p.Role)} accepted the table after a missed call.":$"{Name(p.Role)} accepted the push-out.");
                else if(command.Kind=="return-push") Note(missedCall?$"{Name(p.Role)} returned the table after a missed call.":$"{Name(p.Role)} passed the push-out back.");
                aim=null; Publish();
            }
            else p.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Action not legal on this board."));
        }
    }
    private bool Rerack()
    {
        ++rack; breaker=match.Options.Breaker(rack); scored=rotated=false; rotatedFrom=rotatedTo=null; readySeats.Clear();
        if(match.Options.BoardGame is { } board)
        {
            boardGame=CreateBoardGame(SeatCount);
            completedBoardSeats=null;
            boardStarted=true;
            evidenceDeadline=0;
            Note($"New game. {Name(boardGame.ActionSeat)} to play.");
            return true;
        }
        aim=null; match.Rack(breaker);
        if(match.Options.Bowling is { } format)
        {
            bowling=new(format,breaker,match.Options.LaneMode); bowlReplay=null;
            Note($"New game. {Name(ShooterSeat)} to bowl.");
            return true;
        }
        if(darts is not null)
        {
            darts.Reset(breaker); dartVisit.Clear(); lastDart=null; nextDartVisit=false;
            dartResultHome=dartResultAway=null;
            Note($"New leg. {Name(ShooterSeat)} to throw.");
        }
        else Note($"New rack. {Name(ShooterSeat)} to break.");
        return true;
    }
    private string Name(int seat)=>guests.FirstOrDefault(g=>g.Seat==seat)?.Name??
        (seat is 0 or 1?privateLabels[seat]:null)??$"Player {seat+1}";
    private string SideName(int side)=>match.Options.TeamPlay?$"Team {side+1}":Name(side);
    private void RecordResult(int winner)
    {
        foreach(var g in guests.Where(g=>g.Seat is 0 or 1))
        {
            var score=standings.GetValueOrDefault(g.GuestId)??new(g.GuestId,g.Name,0,0);
            standings[g.GuestId]=g.Seat==winner?score with {Wins=score.Wins+1}:score with {Losses=score.Losses+1};
        }
    }
    private void RotateChallenger(int winner)
    {
        if(rotated||challenges.Count==0) return;
        int loser=1-winner;
        int outgoing=guests.FindIndex(g=>g.Seat==loser);
        if(outgoing<0||!guests.Any(g=>g.Seat==winner)) return;
        while(challenges.Count>0)
        {
            var id=challenges[0]; challenges.RemoveAt(0);
            var challenger=peers.Find(p=>p.Role<0&&p.GuestId==id);
            int incoming=guests.FindIndex(g=>g.Seat<0&&g.GuestId==id);
            if(challenger is null||incoming<0) continue;
            var old=guests[outgoing];
            guests[outgoing]=old with {Seat=-1};
            guests[incoming]=guests[incoming] with {Seat=loser};
            if(peers.Find(p=>p.GuestId==old.GuestId) is { } previous) previous.Role=-1;
            challenger.Role=loser;
            rotatedFrom=old.GuestId; rotatedTo=id;
            readySeats.Clear(); rotated=true;
            Note($"{Name(loser)} takes the next rack against {Name(winner)}.");
            return;
        }
    }
    private void UndoRotation(Peer challenger)
    {
        int previous=guests.FindIndex(g=>g.GuestId==rotatedFrom&&g.Seat<0);
        int incoming=guests.FindIndex(g=>g.GuestId==rotatedTo&&g.Seat==challenger.Role);
        if(previous<0||incoming<0||challenger.Role<0) return;
        int seat=challenger.Role;
        guests[previous]=guests[previous] with {Seat=seat};
        guests[incoming]=guests[incoming] with {Seat=-1};
        if(peers.Find(p=>p.GuestId==rotatedFrom) is { } old) old.Role=seat;
        if(rotatedFrom is { } id) challenges.Remove(id);
        challenger.Role=-1; rotated=false; rotatedFrom=rotatedTo=null;
        readySeats.Clear();
    }
    private void Note(string text)
    {
        feed.Enqueue(new(rack,text));
        if(feed.Count>12) feed.Dequeue();
    }
    private void Settled()
    {
        if(match.Aborted) { Note("Rack stopped by the simulation."); return; }
        var pots=match.Table.Events.Where(ev=>ev.Kind==ShotEventKind.Pocket&&ev.Ball!=0).Select(ev=>ev.Ball).ToArray();
        var who=Name(movingSeat);
        if(pots.Length>0) Note($"{who} pocketed {string.Join(", ",pots)}.");
        var foul=match.LastRuling?.Foul??Foul.None;
        if(foul==Foul.Scratch&&Finished&&match.Options.Game==GameKind.EightBall&&!pots.Contains(8))
            Note($"{who} scratched while on the 8. Loss of rack.");
        else if(foul!=Foul.None) Note($"{who} — {FeedText.FoulLabel(foul)}.");
        else if(movingCallBall is int ball&&movingCallPocket is int pocket&&
                !match.Table.Events.Any(ev=>ev.Kind==ShotEventKind.Pocket&&ev.Ball==ball&&ev.Other==pocket))
            Note($"{who} missed the called shot.");
        else if(pots.Length==0&&!match.State.PushDecision) Note($"{who} pocketed no object ball.");
        if(match.LastRuling?.RespotTen==true)Note("The 10 was spotted.");
        if(match.LastRuling?.Respotted is {Length:>0} spotted)Note($"Balls spotted: {string.Join(", ",spotted)}.");
        if(match.LastRuling?.Refill==true)Note("New rack. Remaining lives carry over.");
        if(!Finished)
            Note(match.State.MissedCallChoice?$"{Name(ShooterSeat)} can accept or return the table.":
                match.State.PushDecision?$"{Name(ShooterSeat)} can accept or return the push-out.":
                match.NeedsPlacement?$"{Name(ShooterSeat)} has ball in hand.":$"{Name(ShooterSeat)} to shoot.");
    }
    private void Publish(bool increment=true,PoolSample[]? samples=null)
    {
        if(increment) ++seq;
        if(!scored&&Winner is int winner)
        {
            if((!match.Options.PartyPool||SeatCount==2)&&winner<wins.Length) wins[winner]++;
            scored=true;
            if(IsDarts) { dartResultHome=Name(0); dartResultAway=Name(1); }
            if(WinnerStays) RecordResult(winner);
            Note($"{SideName(winner)} won the {(IsBowling?"game":IsDarts?"leg":"rack")}.");
        }
        if(WinnerStays&&Winner is int retainedWinner) RotateChallenger(retainedWinner);
        if(boardGame is {Finished:true}&&completedBoardSeats is null)
            completedBoardSeats=Enumerable.Range(0,SeatCount).Select(seat=>(guests.FirstOrDefault(g=>g.Seat==seat)?.GuestId,Name(seat))).ToArray();
        latest=TableWire.Capture(match,seq) with { Aim=aim,Options=RoomOptions,
            Moving=BowlMoving||match.Table.Active,
            Statistics=IsPool?[..match.Statistics]:null,
            ShotEvents=IsPool&&match.Table.Events.Count>0?match.Table.Events.TakeLast(256).ToArray():null,
            PoolSamples=samples,
            Board=boardGame is null?null:BoardSnapshot(null),
            Poker=poker is null?null:PokerSnapshot(-1),
            Bowling=bowling is null?null:bowling.Snapshot(bowlReplay is { } replay?replay with {ElapsedMs=(int)Math.Clamp(Environment.TickCount64-bowlStart,0,replay.DurationMs)}:null) with {ReleaseCenter=bowlCenter},
            State=darts is null?match.State:new(darts.Winner is null?EightBallPhase.Assigned:EightBallPhase.Finished,darts.Shooter,BallGroup.Open,Winner:darts.Winner),
            Darts=darts is null?null:new(darts.Remaining(0),darts.Remaining(1),darts.Shooter,darts.DartsUsed,darts.Winner,dartNumber,
                [..dartVisit],lastDart,dartResultHome,dartResultAway),
            Feed=[..feed], Tournament=tournament,
            Session=Title is null?null:new(rack,wins[0],wins[1],ShooterSeat,[..nextSeats],[..readySeats.Order()],IsBoard?BoardWaiting:Waiting,
                WinnerStays?[..standings.Values.OrderByDescending(s=>s.Wins).ThenBy(s=>s.Losses).ThenBy(s=>s.Name)]:null,
                WinnerStays?[..challenges.Select(id=>guests.First(g=>g.GuestId==id)).Select(g=>new ChallengeEntry(g.GuestId,g.Name))]:null,CanChangeSeats:CanChangeDoublesSeats,BoardLobby:FlexibleBoardLobby?new(BoardCapacity,BoardGame.MinimumBoardSeats(match.Options.BoardGame!.Value),ConnectedBoardPlayers,BoardRecruiting):null),
            Clock=match.Options.ShotClockSeconds==0?null:new((int)Math.Ceiling(match.TimeLeft),
                match.Timeouts(0),match.Timeouts(1),match.LastTimedOutSeat,
                ClockRunning),
            Guests=Title is null?PrivateRoster():guests.Where(g=>g.Seat>=0||peers.Any(p=>p.GuestId==g.GuestId)||guests.Count<=18).Select(g=>
            new GuestPresence(g.GuestId,g.Name,g.Seat,peers.Any(p=>p.GuestId==g.GuestId),g.Cue)).ToArray() };
        foreach(var p in peers)p.Out.Writer.TryWrite(NoticeFor(p));
    }
    private RelayNotice NoticeFor(Peer peer)
    {
        var notice=new RelayNotice("frame",Frame:latest,CurrentSeat:peer.Role,CurrentOwner:guests.Any(g=>g.GuestId==peer.GuestId&&g.Owner));
        if(boardGame is not null)return notice with {Frame=latest with {Board=BoardSnapshot(peer)}};
        if(poker is not null)return notice with {Frame=latest with {Poker=PokerSnapshot(peer.Role)}};
        return notice;
    }
    private GuestPresence[] PrivateRoster() =>
        [..Enumerable.Range(0,2).Select(i=>new GuestPresence($"seat-{i}",Name(i),i,peers.Any(p=>p.Role==i))),
         ..peers.Where(p=>p.Role<0).Select(p=>new GuestPresence(p.PresenceId,p.DisplayName??"Spectator",-1,true))];
    internal void TickClock(double elapsed)
    {
        lock(gate)
        {
            if(!ClockRunning || match.Options.ShotClockSeconds==0) return;
            int previous=(int)Math.Ceiling(match.TimeLeft);
            int expired=ShooterSeat;
            if(match.AdvanceClock(elapsed,expired))
            {
                AdvancePartner(expired); aim=null; Note($"{Name(expired)} ran out of time.");
                if(!Finished) Note($"{Name(ShooterSeat)} to shoot.");
                Publish();
            }
            else if(previous!=(int)Math.Ceiling(match.TimeLeft)) Publish(false);
        }
    }
    private void ArmPoker()
    {
        var now=Environment.TickCount64;
        pokerDeadline=now+(poker?.Actor is int bot&&onlinePokerBots.ContainsKey(bot)?650:tournament&&poker?.Actor is int seat&&!peers.Any(p=>p.Role==seat)?2500:45_000);
        pokerNextDeal=now+5500;
    }
    private void TickPoker()
    {
        if(poker is null)return;
        long now=Environment.TickCount64;
        bool changed=false;
        foreach(var (seat,when) in pokerAway.ToArray())
        {
            if(tournament||now-when<90000)continue;
            pokerAway.Remove(seat);if(!onlinePokerBots.ContainsKey(seat))poker.Leave(seat);
            int index=guests.FindIndex(g=>g.Seat==seat);
            if(index>=0)guests[index]=guests[index] with {Seat=-1};
            changed=true;ArmPoker();
        }
        if(poker.Actor>=0&&now>=pokerDeadline)
        {
            int seat=poker.Actor;
            if(onlinePokerBots.TryGetValue(seat,out var skill))
            {
                var move=PokerBot.Choose(poker.View(seat),skill,Random.Shared);
                poker.Act(seat,move.Move,move.Target);
                Note($"CPU {seat+1}: {move.Move}");
            }
            else
            {
                poker.Act(seat,poker.Street==PokerStreet.Exchange?PokerMove.Exchange:poker.View(seat).ToCall==0?PokerMove.Check:PokerMove.Fold);
                Note($"{Name(seat)} timed out.");
            }
            changed=true;ArmPoker();
        }
        if(!tournament&&poker.Street==PokerStreet.Complete&&now>=pokerNextDeal)
        {
            changed|=RefreshPokerBots();
            var eligible=peers.Where(p=>p.Role>=0).Select(p=>p.Role).Concat(onlinePokerBots.Keys).ToHashSet();
            if(peers.Any(p=>p.Role>=0)&&poker.Deal(eligible:eligible)){changed=true;ArmPoker();}
        }
        if(changed)Publish();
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
                    if(IsBrightTrial)
                    {
                        if(boardGame!.TickTrialTimer(BoardWaiting)){Note(boardGame.View(-1).Message);Publish();}
                        continue;
                    }
                    if(IsDominion)
                    {
                        if(BoardWaiting)boardGame!.ResetDominionTimer();
                        else if(boardGame!.TickDominionTimer()){Note(boardGame.View(-1).Message);Publish();}
                        continue;
                    }
                    if(IsQuips)
                    {
                        if(BoardWaiting)boardGame!.ResetQuipTimer();
                        else if(boardGame!.TickQuipTimer()){Note(boardGame.View(-1).Message);Publish();}
                        continue;
                    }
                    if(IsGuild)
                    {
                        if(BoardWaiting)guildBidDeadline=Environment.TickCount64+20_000;
                        else if(boardGame!.GuildAuctionActive&&Environment.TickCount64>=guildBidDeadline&&
                            boardGame.Apply(boardGame.ActionSeat,new("pass-bid"),out _))
                        {guildBidDeadline=Environment.TickCount64+20_000;Publish();}
                        continue;
                    }
                    if(IsMystery)
                    {
                        if(boardStarted&&boardGame!.AwaitingCaseResponse&&Environment.TickCount64>=evidenceDeadline&&boardGame.AutoRefuteCase())
                        {Note(boardGame.View(-1).Message);Publish();}
                        continue;
                    }
                    if(poker is not null){TickPoker();continue;}
                    if(bowling is not null)
                    {
                        if(bowlReplay is { } rolling&&Environment.TickCount64-bowlStart>=rolling.DurationMs)
                        {
                            bowling.Roll(rolling.Fallen); bowlReplay=null;
                            Note($"{Name(rolling.Seat)} knocked down {System.Numerics.BitOperations.PopCount((uint)rolling.Fallen)} pins.");
                            if(Finished&&Winner is null) Note("Game tied.");
                            Publish();
                        }
                        continue;
                    }
                    if(match.Table.Active)
                    {
                        // Send interior poses for spin interpolation and sharp changes in direction.
                        // The publication itself carries the final tick, including the settled pose.
                        List<PoolSample>? samples=null;
                        while(carry>=Practice.StepSeconds && match.Table.Active)
                        {
                            int eventsBefore=match.Table.Events.Count;
                            match.Step();
                            carry-=Practice.StepSeconds;
                            if(match.Table.Active&&carry>=Practice.StepSeconds&&samples is not {Count:>=6}&&
                               (match.Table.Events.Count!=eventsBefore||match.Table.Tick%8==0))
                                (samples??=[]).Add(new(match.Table.Tick,TableWire.CaptureBalls(match.Table)));
                        }
                        if(!match.Table.Active) Settled();
                        Publish(samples:samples?.ToArray());
                    }
                    else TickClock(elapsed);
                    if(!match.Table.Active) carry=0;
                }
            }
        }
        catch(OperationCanceledException) when(stop.IsCancellationRequested) {}
    }
}














