using System.Collections.Concurrent;
using Poolshark.Core;

sealed record Guest(string GuestId,string Name,string Token,int Seat,CueStyle Cue,bool Owner=false)
{
    public GuestTicket Ticket(string code) => new(code,GuestId,Token,Seat,Owner,Pool26:true,Cards29:true,Bowling33:true,Euchre:true);
}

sealed class Lobby(ConcurrentDictionary<string,Room> rooms,CancellationToken stop)
{
    private readonly object gate=new();
    private static string? Clean(string? input,int limit)
    {
        var trimmed=input?.Trim();
        return trimmed is {Length:>0} && trimmed.Length<=limit &&
            !trimmed.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)?trimmed:null;
    }
    private void Sweep()
    {
        foreach(var pair in rooms)
            if(pair.Value.TryRetire()) rooms.TryRemove(pair.Key,out _);
    }
    public LobbyTable[] List()
    {
        Sweep();
        return rooms.Select(p=>p.Value.Listing(p.Key)).OfType<LobbyTable>().OrderBy(p=>p.Title).ThenBy(p=>p.Code).ToArray();
    }
    public IResult Create(LobbyRequest input)
    {
        var name=Clean(input.Name,LobbyRequest.MaxNameLength);
        var title=Clean(input.Title,LobbyRequest.MaxTitleLength);
        if(input.Options.BoardGame==BoardGameKind.Euchre&&!input.SupportsEuchre)return Results.Conflict(new {error="Update Poolshark for Euchre."});
        if(input.Options.BoardGame is {} gameKind&&BoardGame.TrickGame(gameKind)&&!input.SupportsTricks)return Results.Conflict(new {error="Update Poolshark to play Hearts or Spades."});
        if(input.Options.Bowling!=null&&!input.SupportsBowling33)return Results.Conflict(new {error="Update Poolshark for the new lanes."});
        if(input.Options.RequiresCards&&!input.SupportsCards29)return Results.Conflict(new {error="Update Poolshark to play these card games."});
        if(input.Options.RequiresPoolUpdate&&!input.SupportsPool26)return Results.Conflict(new {error="Update Poolshark to use this pool mode or table setting."});
        if(input.Options.FlexibleBoardLobby&&!input.SupportsFlexibleBoardLobby)return Results.Conflict(new {error="Update Poolshark to open a flexible board game lobby."});
        if(input.Options.BoardGame==BoardGameKind.Dominion&&!input.SupportsDominion)return Results.Conflict(new {error="Update Poolshark to play Crystal Dominion."});
        if(input.Options.BoardGame==BoardGameKind.Quips&&!input.SupportsQuips)return Results.Conflict(new {error="Update Poolshark to play Cards Against Eorzea."});
        if(input.Options.BoardGame==BoardGameKind.Wyrms&&!input.SupportsWyrmAdventure)return Results.Conflict(new {error="Update Poolshark to play Wyrms & Waygates Adventure mode."});
        if(input.Options.BoardGame is { } newGame&&BoardGame.IsNewClassic(newGame)&&!input.SupportsClassicGames)return Results.Conflict(new {error="Update Poolshark to play the new board games."});
        if(input.Options.BoardGame is BoardGameKind.Skyline or BoardGameKind.BrightTrial&&!input.SupportsSkylineTrial) return Results.Conflict(new {error="Update Poolshark to play the new board games."});
        if(input.Options.BoardGame==BoardGameKind.Guild&&input.Options.BoardSeats>4&&!input.SupportsGuildLarge)return Results.Conflict(new {error="Update Poolshark to host a Guild & Gild room with more than four players."});
        if(input.Options.BoardGame==BoardGameKind.Guild&&!input.SupportsGuild) return Results.Conflict(new {error="Update Poolshark to play Guild & Gild."});
        if(input.Options.BoardGame==BoardGameKind.Mystery&&!input.SupportsMysteryTravel) return Results.Conflict(new {error=$"Update Poolshark to use the {BoardGame.MysteryTitle} travel board."});
        if(name is null)return Results.BadRequest(new {error=$"Enter a display name of 1–{LobbyRequest.MaxNameLength} characters."});
        if(title is null)return Results.BadRequest(new {error=$"Enter a room name of 1–{LobbyRequest.MaxTitleLength} characters."});
        if(!input.Options.Valid)return Results.BadRequest(new {error="The selected game options or player count are invalid."});
        if(input.Spectate||!Enum.IsDefined(input.Cue))return Results.BadRequest(new {error="The host must select a valid player seat and cue."});
        if(input.Options.BoardGame==BoardGameKind.ColorMatch&&!input.SupportsColorMatch||input.Options.BoardGame is not null&&!input.SupportsBoard||
            input.Options.Poker is not null&&!input.SupportsPoker||input.Options.Bowling is not null&&!input.SupportsBowling)
            return Results.Conflict(new {error="Update Poolshark to host this game."});
        lock(gate)
        {
            Sweep();
            if(rooms.Count>=32) return Results.StatusCode(503);
            var code=Tokens.New(8);
            var room=new Room([Tokens.New(),Tokens.New()],Tokens.New(),stop,title,input.Options);
            var host=room.Claim(name,false,input.Cue,owner:true)!;
            if(!rooms.TryAdd(code,room)) return Results.StatusCode(503);
            return Results.Ok(host.Ticket(code) with {Darts=room.IsDarts,Bowling=room.IsBowling,Poker=room.IsPoker,Board=room.IsBoard,FlexibleBoardLobby=room.FlexibleBoardLobby});
        }
    }
    public IResult Enter(string id,LobbyRequest input)
    {
        var name=Clean(input.Name,LobbyRequest.MaxNameLength);
        if(name is null)return Results.BadRequest(new {error=$"Enter a display name of 1–{LobbyRequest.MaxNameLength} characters."});
        if(!Enum.IsDefined(input.Cue)||input.Team is not (null or 0 or 1))return Results.BadRequest(new {error="Choose a valid cue and team."});
        if(!rooms.TryGetValue(id,out var room) || room.Title is null) return Results.NotFound();
        if(room.IsEuchre&&!input.SupportsEuchre)return Results.Conflict(new {error="Update Poolshark for Euchre."});
        if(room.RequiresTricks&&!input.SupportsTricks)return Results.Conflict(new {error="Update Poolshark to play Hearts or Spades."});
        if(room.IsBowling&&!input.SupportsBowling33)return Results.Conflict(new {error="Update Poolshark for the new lanes."});
        if(room.RequiresCards&&!input.SupportsCards29)return Results.Conflict(new {error="Update Poolshark to play these card games."});
        if(room.RequiresPoolUpdate&&!input.SupportsPool26)return Results.Conflict(new {error="Update Poolshark to play or watch this pool table."});
        if(room.FlexibleBoardLobby&&!input.SupportsFlexibleBoardLobby)return Results.Conflict(new {error="Update Poolshark to join this board game lobby."});
        if(room.IsDominion&&!input.SupportsDominion)return Results.Conflict(new {error="Update Poolshark to join Crystal Dominion."});
        if(room.IsQuips&&!input.SupportsQuips)return Results.Conflict(new {error="Update Poolshark to join Cards Against Eorzea."});
        if(room.IsWyrmAdventure&&!input.SupportsWyrmAdventure)return Results.Conflict(new {error="Update Poolshark to join Wyrms & Waygates Adventure mode."});
        if(room.IsClassicGames&&!input.SupportsClassicGames)return Results.Conflict(new {error="Update Poolshark to join the new board games."});
        if(room.IsSkylineTrial&&!input.SupportsSkylineTrial) return Results.Conflict(new {error="Update Poolshark to join the new board games."});
        if(room.IsGuildLarge&&!input.SupportsGuildLarge)return Results.Conflict(new {error="Update Poolshark to join a Guild & Gild room with more than four players."});
        if(room.IsGuild&&!input.SupportsGuild) return Results.Conflict(new {error="Update Poolshark to play Guild & Gild."});
        if(room.IsMystery&&!input.SupportsMysteryTravel) return Results.Conflict(new {error=$"Update Poolshark to join {BoardGame.MysteryTitle}."});
        if(room.IsColorMatch&&!input.SupportsColorMatch) return Results.Conflict(new {error=$"Update Poolshark to join {BoardGame.GemsTitle}."});
        if(room.IsBoard&&!input.SupportsBoard) return Results.Conflict(new {error="Update Poolshark to join board games."});
        if(room.IsPoker&&!input.SupportsPoker) return Results.Conflict();
        if(room.IsBowling&&!input.SupportsBowling) return Results.Conflict(new {error="Update Poolshark to join bowling."});
        if(room.IsDarts&&!input.SupportsDarts) return Results.Conflict(new {error="Update Poolshark to join darts."});
        var guest=room.Claim(name,input.Spectate,input.Cue,team:input.Team,rotationAware:input.SupportsRotation);
        if(guest is null) return Results.Conflict(new { error="No places are available for that role." });
        return Results.Ok(guest.Ticket(id) with {Darts=room.IsDarts,Bowling=room.IsBowling,Poker=room.IsPoker,Board=room.IsBoard,FlexibleBoardLobby=room.FlexibleBoardLobby});
    }
}






