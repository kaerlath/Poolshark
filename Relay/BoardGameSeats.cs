using Poolshark.Core;

sealed partial class Room
{
    private (string? GuestId,string Name)[]? completedBoardSeats;

    private BoardGameView BoardSnapshot(Peer? peer)
    {
        int viewer=BoardRecruiting?-1:peer?.Role??-1;
        if(completedBoardSeats is null)return boardGame!.View(viewer);
        if(viewer<0||viewer>=completedBoardSeats.Length||peer?.GuestId is null||completedBoardSeats[viewer].GuestId!=peer.GuestId)
            viewer=-1;
        return boardGame!.View(viewer) with
        {
            CompletedPlayers=completedBoardSeats.Select(seat=>seat.Name).ToArray(),
            CompletedViewer=viewer
        };
    }

    private void RestoreBoardSeat(Peer host,RelayAction action)
    {
        if(retired||tournament||BoardRecruiting||boardGame is not {Finished:false}||!peers.Contains(host)||
            host.GuestId is null||!guests.Any(g=>g.GuestId==host.GuestId&&g.Owner)||
            action.TargetSeat is not int seat||!boardGame.Active(seat)||action.TargetGuestId is not { } id)
            return;
        var reserved=guests.FirstOrDefault(g=>g.Seat==seat);
        var spectator=guests.FirstOrDefault(g=>g.Seat<0&&g.GuestId==id);
        var connection=peers.FirstOrDefault(p=>p.Role<0&&p.GuestId==id);
        if(reserved is null||reserved.Owner||peers.Any(p=>p.Role==seat)||spectator is null||connection is null||
            !string.Equals(reserved.Name,spectator.Name,StringComparison.OrdinalIgnoreCase))
        {
            host.Out.Writer.TryWrite(new("rejected",Error:"Only an away player's matching connected spectator can be restored."));
            return;
        }
        // The owner explicitly confirmed the matching spectator. Revoke the
        // abandoned ticket and move the authenticated spectator connection
        // into the same engine seat, keeping all existing game state.
        guests.Remove(reserved);
        int index=guests.IndexOf(spectator);
        guests[index]=spectator with {Seat=seat};
        connection.Role=seat;
        readySeats.Remove(seat);
        if(AllConnected&&!FlexibleBoardLobby)boardStarted=true;
        lastSeen=DateTimeOffset.UtcNow;
        Note($"{reserved.Name} was restored to seat {seat+1} by the host.");
        Publish();
    }
    private void ChangeBoardLobby(Peer host,RelayAction action)
    {
        if(!FlexibleBoardLobby||retired||tournament||action.Seq!=rack||!peers.Contains(host)||
            host.GuestId is null||!guests.Any(g=>g.Owner&&g.GuestId==host.GuestId))return;
        if(action.Kind=="board-reopen"&&boardGame is {Finished:true})
        {
            boardActualSeats=null;
            boardStarted=false;
            completedBoardSeats=null;
            readySeats.Clear();
            rack++;
            boardGame=CreateBoardGame(BoardCapacity);
            Note("Lobby reopened. Players may join or stand up.");
            Publish();
            return;
        }
        if(action.Kind!="board-start"||!BoardRecruiting)return;
        var seated=guests.Where(g=>g.Seat>=0&&peers.Any(p=>p.GuestId==g.GuestId&&p.Role==g.Seat))
            .OrderBy(g=>g.Seat).ToArray();
        int minimum=BoardGame.MinimumBoardSeats(match.Options.BoardGame!.Value);
        if(seated.Length<minimum)
        {
            host.Out.Writer.TryWrite(new("rejected",Error:$"At least {minimum} connected players are required."));
            return;
        }
        // Construct the match for the actual group before changing any
        // reservations. The engine indices must be contiguous.
        var started=CreateBoardGame(seated.Length);
        for(int i=0;i<guests.Count;i++)
        {
            var guest=guests[i];
            if(guest.Seat<0)continue;
            int newSeat=Array.FindIndex(seated,g=>g.GuestId==guest.GuestId);
            guests[i]=guest with {Seat=newSeat};
            if(peers.Find(p=>p.GuestId==guest.GuestId) is { } peer)peer.Role=newSeat;
        }
        boardActualSeats=seated.Length;
        boardGame=started;
        boardStarted=true;
        completedBoardSeats=null;
        readySeats.Clear();
        evidenceDeadline=0;
        Note($"Game started with {seated.Length} players. {Name(boardGame.ActionSeat)} to play.");
        Publish();
    }

    private BoardGame CreateBoardGame(int count)=>new(match.Options.BoardGame!.Value,count,match.Options.GuildRounds,
        quipPacks:match.Options.QuipPacks,quipTarget:match.Options.QuipTarget,quipTimer:match.Options.QuipTimer,trialDeck:trialDeck,rules:match.Options.Rules);
    private void ChangeBoardSeat(Peer peer,RelayAction action)
    {
        if(!peers.Contains(peer)||peer.GuestId is null)return;
        int guestIndex=guests.FindIndex(guest=>guest.GuestId==peer.GuestId&&guest.Seat==peer.Role);
        if(guestIndex<0)return;
        if(retired||tournament||(!BoardRecruiting&&boardGame is not {Finished:true})||action.Seq!=rack)
        {
            peer.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Board game seats can change before or between games."));
            return;
        }

        var guest=guests[guestIndex];
        if(action.Kind=="board-stand")
        {
            if(peer.Role<0)return;
            readySeats.Remove(peer.Role);
            guests[guestIndex]=guest with {Seat=-1};
            peer.Role=-1;
            Note($"{guest.Name} stood up.");
        }
        else
        {
            if(peer.Role>=0||action.TargetSeat is not int seat||seat<0||seat>=SeatCount||
                guests.Any(other=>other.Seat==seat))
            {
                peer.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"That seat is no longer open."));
                return;
            }
            readySeats.Remove(seat);
            guests[guestIndex]=guest with {Seat=seat};
            peer.Role=seat;
            Note($"{guest.Name} took seat {seat+1}.");
        }
        lastSeen=DateTimeOffset.UtcNow;
        Publish();
    }
}
