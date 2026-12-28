using System.Net.Http.Json;
using System.Text.Json;
using Poolshark.Core;

namespace Poolshark;

internal sealed class LobbyClient : IDisposable
{
    private readonly HttpClient http=new() {Timeout=TimeSpan.FromSeconds(50)};
    public static bool ValidRelay(string root)
    {
        try { _=Address(root,"/lobby"); return true; }
        catch(InvalidOperationException) { return false; }
    }
    private static Uri Address(string root,string path)
    {
        if(!Uri.TryCreate(root,UriKind.Absolute,out var uri) ||
           !(uri.Scheme=="wss" || uri.Scheme=="ws"&&uri.IsLoopback) ||
           uri.UserInfo.Length>0 || uri.Query.Length>0 || uri.Fragment.Length>0)
            throw new InvalidOperationException("Invalid relay URL.");
        var builder=new UriBuilder(uri) { Scheme=uri.Scheme=="wss"?"https":"http",
            Port=uri.IsDefaultPort?-1:uri.Port,Path=uri.AbsolutePath.TrimEnd('/')+path };
        return builder.Uri;
    }

    public async Task<LobbyTable[]> List(string root) =>
        await http.GetFromJsonAsync<LobbyTable[]>(Address(root,"/lobby")) ?? [];
    public async Task<TournamentListing[]> Tournaments(string root) =>
        await http.GetFromJsonAsync<TournamentListing[]>(Address(root,"/tournaments")) ?? [];
    private static string EventPath(string code)
        => code.Length==16&&code.All(Uri.IsHexDigit)?"/tournaments/"+code:throw new ArgumentException("Invalid tournament code.");
    public async Task<TournamentTicket> EnterTournament(string root,string? code,TournamentRequest input)
    {
        if(code is null&&input.Options.PartyPool)throw new InvalidOperationException("Pool tournaments require 8-ball, 9-ball or 10-ball.");
        using var response=await http.PostAsJsonAsync(Address(root,code is null?"/tournaments":EventPath(code)+"/join"),input with {SupportsDarts=true,SupportsBowling=true,SupportsBowling33=true,SupportsPoker=true,SupportsPool26=true,SupportsCards29=true});
        if(code is null&&input.Options.RequiresPoolUpdate&&input.Options.Valid&&response.StatusCode==System.Net.HttpStatusCode.BadRequest)
            throw new InvalidOperationException("The relay rejected these tournament options. Check the names and make sure the pool relay is up to date.");
        if(response.StatusCode==System.Net.HttpStatusCode.Conflict) throw new InvalidOperationException("The tournament is full or that display name is already registered.");
        response.EnsureSuccessStatusCode();
        var ticket=await response.Content.ReadFromJsonAsync<TournamentTicket>()??throw new InvalidOperationException("No tournament ticket received.");
        if(code is null&&(input.Options.RequiresPoolUpdate&&!ticket.Pool26||input.Options.RequiresCards&&!ticket.Cards29))
        {
            await CancelTournament(root,ticket);
            throw new InvalidOperationException("Deploy the matching game relay before opening registration with these settings.");
        }
        if(code is null&&input.Options.Poker is not null&&!ticket.Poker)
        {
            await CancelTournament(root,ticket);
            throw new InvalidOperationException("Deploy the matching poker relay before opening registration.");
        }
        if(code is null&&input.Options.Bowling is not null&&(!ticket.Bowling||!ticket.Bowling33))
        {
            await CancelTournament(root,ticket);
            throw new InvalidOperationException("This room or event relay does not support bowling. Deploy the matching relay first.");
        }
        if(code is null&&input.Options.Darts is not null&&!ticket.Darts)
        {
            await CancelTournament(root,ticket);
            throw new InvalidOperationException("This relay is not yet serving darts tournaments. Deploy the 0.12.0 relay first.");
        }
        return ticket;
    }
    public async Task<TournamentView> Tournament(string root,string code,string? token)
    {
        using var request=new HttpRequestMessage(HttpMethod.Get,Address(root,EventPath(code)));
        if(token is not null) request.Headers.Authorization=new("Bearer",token);
        request.Headers.CacheControl=new() {NoStore=true};
        using var response=await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<TournamentView>()??throw new InvalidOperationException("No bracket received.");
    }
    public async Task CancelTournament(string root,TournamentTicket ticket)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Address(root,EventPath(ticket.Code)+"/cancel"));
        request.Headers.Authorization=new("Bearer",ticket.Token);
        using var response=await http.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }

    public async Task<GuestTicket> Enter(string root,string? code,LobbyRequest input)
    {
        if(code is not null && (code.Length!=16||!code.All(Uri.IsHexDigit)))
            throw new InvalidOperationException("Invalid table code.");
        using var response=await http.PostAsJsonAsync(Address(root,code is null?"/lobby":$"/lobby/{code.ToLowerInvariant()}/join"),input with {SupportsDarts=true,SupportsBowling=true,SupportsBowling33=true,SupportsPoker=true,SupportsBoard=true,SupportsColorMatch=true,SupportsMysteryTravel=true,SupportsGuild=true,SupportsSkylineTrial=true,SupportsClassicGames=true,SupportsWyrmAdventure=true,SupportsQuips=true,SupportsDominion=true,SupportsGuildLarge=true,SupportsFlexibleBoardLobby=true,SupportsEuchre=true,SupportsTricks=true,SupportsPool26=true,SupportsCards29=true});
        if(!response.IsSuccessStatusCode&&response.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.Conflict)
        {
            string? detail=null;
            try
            {
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if(json.RootElement.ValueKind==JsonValueKind.Object&&json.RootElement.TryGetProperty("error",out var error)&&error.ValueKind==JsonValueKind.String)
                    detail=error.GetString();
            }
            catch(JsonException){}
            if(code is null&&input.Options.RequiresPoolUpdate&&input.Options.Valid&&response.StatusCode==System.Net.HttpStatusCode.BadRequest)
                throw new InvalidOperationException((detail??"The relay rejected the table settings.")+" Make sure the pool relay is up to date.");
            if(!string.IsNullOrWhiteSpace(detail))throw new InvalidOperationException(detail);
            if(response.StatusCode==System.Net.HttpStatusCode.Conflict)throw new InvalidOperationException("This role is full or the relay needs an update. Try spectating.");
            throw new InvalidOperationException("The room name, display name or game options were rejected by the relay.");
        }
        if(response.StatusCode==System.Net.HttpStatusCode.NotFound) throw new InvalidOperationException("Table expired or public lobby is not enabled on this relay.");
        response.EnsureSuccessStatusCode();
        var ticket=await response.Content.ReadFromJsonAsync<GuestTicket>() ?? throw new InvalidOperationException("No guest ticket received.");
        if(code is null&&(input.Options.RequiresPoolUpdate&&!ticket.Pool26||input.Options.RequiresCards&&!ticket.Cards29))
        {
            if(ticket.Owner)await End(new(root,ticket.Code,ticket.Token,ticket.Seat,true));
            throw new InvalidOperationException("Deploy the matching game relay before creating a table with these settings.");
        }
        if(code is null&&input.Options.BoardGame is not null&&(!ticket.Board||input.Options.FlexibleBoardLobby&&!ticket.FlexibleBoardLobby))
        {
            if(ticket.Owner) await End(new(root,ticket.Code,ticket.Token,ticket.Seat,true));
            throw new InvalidOperationException("Deploy the matching relay before creating board game rooms.");
        }
        if(code is null&&input.Options.Poker is not null&&!ticket.Poker)
        {
            if(ticket.Owner) await End(new(root,ticket.Code,ticket.Token,ticket.Seat,true));
            throw new InvalidOperationException("Deploy the matching Hold'em relay before creating a table.");
        }
        if(code is null&&input.Options.Bowling is not null&&(!ticket.Bowling||!ticket.Bowling33))
        {
            if(ticket.Owner) await End(new(root,ticket.Code,ticket.Token,ticket.Seat,true));
            throw new InvalidOperationException("This room or event relay does not support bowling. Deploy the matching relay first.");
        }
        if(code is null&&input.Options.Darts is not null&&!ticket.Darts)
        {
            if(ticket.Owner) await End(new(root,ticket.Code,ticket.Token,ticket.Seat,true));
            throw new InvalidOperationException("This relay is not yet serving online darts. Deploy the 0.12.0 relay before creating a darts table.");
        }
        return ticket;
    }
    public async Task End(SavedSeat owner)
    {
        if(owner.Table.Length!=16 || !owner.Table.All(Uri.IsHexDigit) || !owner.Owner)
            throw new InvalidOperationException("Only the creator can end this table.");
        using var req=new HttpRequestMessage(HttpMethod.Post,Address(owner.Url,$"/lobby/{owner.Table.ToLowerInvariant()}/end"));
        req.Headers.Authorization=new("Bearer",owner.Token);
        using var response=await http.SendAsync(req);
        if(response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            throw new InvalidOperationException("The relay did not accept this table owner ticket.");
        if(response.StatusCode==System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException("This table is gone, or the relay has not been updated.");
        response.EnsureSuccessStatusCode();
    }
    public void Dispose()=>http.Dispose();
}




