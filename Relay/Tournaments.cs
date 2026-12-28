using System.Collections.Concurrent;
using System.Security.Cryptography;
using Poolshark.Core;

internal sealed partial class Tournaments(ConcurrentDictionary<string,Room> rooms,CancellationToken stop,TimeProvider? time=null)
{
    private DateTimeOffset Now=> (time??TimeProvider.System).GetUtcNow();
    private sealed record Entrant(string Name,string Token)
    {
        public string Id { get; }=Guid.NewGuid().ToString("N");
    }
    private sealed class Event(string code,string title,TournamentRequest request)
    {
        public readonly List<Entrant> Players=[];
        public string Code { get; }=code;
        public string Title { get; }=title;
        public TournamentRequest Request { get; }=request;
        public Bracket? Bracket;
        public readonly Dictionary<int,(string Code,Room Room)> PokerTables=[];
        public readonly List<string> PokerRetired=[];
        public readonly Dictionary<string,GuestTicket> PokerSeats=[];
        public string? PokerWinner;
        public DateTimeOffset? PokerStarted, PokerFirstPeer;
        public int PokerRound;
        public DateTimeOffset Expires;
        public bool Cancelled;
        public string Organizer="";
    }
    private readonly object gate=new();
    private readonly Dictionary<string,Event> events=new(StringComparer.Ordinal);
    private static string? Clean(string? input,int limit)
    {
        var value=input?.Trim();
        return value is { Length:>0 }&&value.Length<=limit &&
            !value.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)?value:null;
    }
    private static TournamentListing Summary(Event e)=>new(e.Code,e.Title,e.Players.Count,e.Request.Size,e.Request.Format,
        e.Request.Options.GameLabel,e.Bracket is not null||e.PokerStarted is not null,e.Bracket?.Champion is not null||e.PokerWinner is not null||e.Cancelled,e.Request.Options.Poker is not null);
    public TournamentListing[] List()
    {
        lock(gate)
        {
            Advance();
            return events.Values.Where(e=>!e.Cancelled).OrderBy(e=>Summary(e).Finished).ThenBy(e=>e.Title).Select(Summary).ToArray();
        }
    }
    public IResult Create(TournamentRequest input)
    {
        var name=Clean(input.Name,64);
        var title=Clean(input.Title,48);
        if(input.Options.PartyPool)return Results.BadRequest(new {error="Pool tournaments require a head-to-head game."});
        if(input.Options.RequiresCards&&!input.SupportsCards29)return Results.Conflict(new {error="Update Poolshark to play these card games."});
        if(input.Options.RequiresPoolUpdate&&!input.SupportsPool26)return Results.Conflict(new {error="Update Poolshark to host this pool tournament."});
        if(name is null||title is null||(input.Options.Poker is not null?input.Size is <2 or >50||!input.SupportsPoker:input.Size is not (4 or 8 or 16))||!Enum.IsDefined(input.Format)||!input.Options.Valid||input.Options.Doubles||input.Options.PokerBots!=0||input.Options.BoardGame is not null||input.Options.WinnerStays||input.Options.Bowling is { } bowl&&(bowl!=BowlingFormat.Singles2||!input.SupportsBowling||!input.SupportsBowling33))
            return Results.BadRequest();
        lock(gate)
        {
            Advance();
            if(events.Count>=12) return Results.StatusCode(503);
            var e=new Event(Tokens.New(8),title,input with {Options=input.Options with {Break=BreakChoice.Random}}){Expires=Now.AddHours(4)};
            var player=new Entrant(name,Tokens.New());
            e.Organizer=player.Token;
            e.Players.Add(player);
            events.Add(e.Code,e);
            return Results.Ok(new TournamentTicket(e.Code,player.Token,true,e.Request.Options.Darts is not null,e.Request.Options.Bowling is not null,e.Request.Options.Poker is not null,Pool26:true,Cards29:true,Bowling33:true));
        }
    }
    public IResult Enter(string code,TournamentRequest input)
    {
        var name=Clean(input.Name,64);
        if(name is null) return Results.BadRequest();
        lock(gate)
        {
            Advance();
            if(!events.TryGetValue(code,out var e)||e.Cancelled) return Results.NotFound();
            if(e.Request.Options.RequiresCards&&!input.SupportsCards29)return Results.Conflict(new {error="Update Poolshark to play these card games."});
        if(e.Request.Options.RequiresPoolUpdate&&!input.SupportsPool26)return Results.Conflict(new {error="Update Poolshark to join this pool tournament."});
            if(e.Request.Options.Poker is not null&&!input.SupportsPoker) return Results.Conflict();
            if(e.Request.Options.Bowling is not null&&(!input.SupportsBowling||!input.SupportsBowling33)) return Results.Conflict();
            if(e.Request.Options.Darts is not null&&!input.SupportsDarts) return Results.Conflict();
            if(e.Bracket is not null||e.PokerStarted is not null||e.Players.Count>=e.Request.Size||e.Players.Any(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase))) return Results.Conflict();
            var entrant=new Entrant(name,Tokens.New());
            e.Players.Add(entrant);
            if(e.Players.Count==e.Request.Size)
            {
                for(int i=e.Players.Count-1;i>0;i--)
                {
                    int j=RandomNumberGenerator.GetInt32(i+1);
                    (e.Players[i],e.Players[j])=(e.Players[j],e.Players[i]);
                }
                if(e.Request.Options.Poker is null)e.Bracket=new(e.Request.Size,e.Request.Format);
                Advance();
            }
            return Results.Ok(new TournamentTicket(e.Code,entrant.Token,false,e.Request.Options.Darts is not null,e.Request.Options.Bowling is not null,e.Request.Options.Poker is not null,Pool26:true,Cards29:true,Bowling33:true));
        }
    }
    public IResult Get(string code,string? auth)
    {
        lock(gate)
        {
            Advance();
            if(!events.TryGetValue(code,out var e)) return Results.NotFound();
            GuestTicket? seat=null;
            int entrant=e.Players.FindIndex(p=>Tokens.Equal(auth,"Bearer "+p.Token));
            if(e.Request.Options.Poker is not null)return PokerViewFor(e,entrant);
            var bracket=e.Bracket;
            var matches=new List<BracketMatch>();
            if(bracket is not null)
            {
                string Display(Bracket.Source source)=>bracket.Player(source) is int i?e.Players[i].Name:
                    $"{(source.Lose?"Loser":"Winner")} of M{source.Index+1}";
                for(int i=0;i<bracket.Pairs.Count;i++)
                {
                    var pair=bracket.Pairs[i];
                    matches.Add(new(i+1,pair.Label,Display(pair.Left),Display(pair.Right),pair.Code,
                        pair.Winner is int w?e.Players[w].Name:null,pair.Winner is not null));
                    if(!e.Cancelled&&entrant>=0&&pair.Winner is null&&pair.Tickets is { } issued)
                    {
                        if(bracket.Player(pair.Left)==entrant) seat=issued[0];
                        else if(bracket.Player(pair.Right)==entrant) seat=issued[1];
                    }
                }
            }
            return Results.Ok(new TournamentView(Summary(e),e.Players.Select(p=>p.Name).ToArray(),[..matches],
                bracket?.Champion is int champion?e.Players[champion].Name:null,seat,e.Cancelled));
        }
    }
    public IResult Cancel(string code,string? auth)
    {
        lock(gate)
        {
            Advance();
            if(!events.TryGetValue(code,out var e)||e.Cancelled||e.Bracket?.Champion is not null||e.PokerWinner is not null) return Results.NotFound();
            if(!Tokens.Equal(auth,"Bearer "+e.Organizer)) return Results.Unauthorized();
            e.Cancelled=true;
            Retire(e);
            e.Expires=Now.AddMinutes(15);
            return Results.Ok();
        }
    }
    private void Retire(Event e)
    {
        foreach(var pokerCode in e.PokerTables.Values.Select(t=>t.Code).Concat(e.PokerRetired))
            if(rooms.TryRemove(pokerCode,out var pokerRoom))pokerRoom.Close();
        if(e.Bracket is null) return;
        foreach(var pair in e.Bracket.Pairs)
            if(pair.Code is { } code && rooms.TryRemove(code,out var room)) room.Close();
    }
    // Only the relay's result advances the bracket. No participant submits a winner.
    private void Advance()
    {
        var now=Now;
        foreach(var e in events.Values)
            if(e.Bracket is { } bracket)
                foreach(var p in bracket.Pairs)
                    if(p.CompletedAt is { } ended&&now-ended>=TimeSpan.FromSeconds(45)&&p.Code is { } code)
                    {
                        if(rooms.TryRemove(code,out var finished)) finished.Close();
                        p.Room=null; p.Code=null; p.Tickets=null;
                    }
        foreach(var e in events.Values.ToArray())
        {
            if(e.Expires<=now) { Retire(e); events.Remove(e.Code); continue; }
            if(e.Cancelled)continue;
            if(e.Request.Options.Poker is not null){AdvancePoker(e,now);continue;}
            if(e.Bracket is not { Champion:null } b) continue;
            for(int i=0;i<b.Pairs.Count;i++)
            {
                var p=b.Pairs[i];
                if(p.Winner is not null) continue;
                if(p.Room is { } live)
                {
                    var (winner,retry)=live.TournamentOutcome;
                    if(winner is int seat)
                    {
                        if(b.Resolve(i,seat))
                        {
                            p.CompletedAt=now;
                            e.Expires=now.AddHours(4);
                            if(b.Champion is not null) break;
                        }
                        continue;
                    }
                    if(!retry) continue;
                    live.Close();
                    if(p.Code is { } previous) rooms.TryRemove(previous,out _);
                    p.Room=null; p.Tickets=null; p.Code=null;
                }
                if(rooms.Count>=32||b.Player(p.Left) is not int a||b.Player(p.Right) is not int z) continue;
                var code=Tokens.New(8);
                var room=new Room([Tokens.New(),Tokens.New()],Tokens.New(),stop,$"{e.Title} · M{i+1}",e.Request.Options,tournament:true);
                var left=room.ReserveTournamentSeat(e.Players[a].Name,0);
                var right=room.ReserveTournamentSeat(e.Players[z].Name,1);
                if(!rooms.TryAdd(code,room)) { room.Close(); continue; }
                p.Room=room; p.Code=code; p.Tickets=[left.Ticket(code),right.Ticket(code)];
            }
        }
    }
    public async Task Run()
    {
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(2));
        try { while(await timer.WaitForNextTickAsync(stop)) lock(gate) Advance(); }
        catch(OperationCanceledException) when(stop.IsCancellationRequested) {}
    }
}
