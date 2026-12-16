using Poolshark.Core;

sealed partial class Room
{
    private (string? GuestId,string Name)[]? completedBoardSeats;

    private BoardGameView BoardSnapshot(Peer? peer)
    {
        int viewer=peer?.Role??-1;
        if(completedBoardSeats is null)return boardGame!.View(viewer);
        if(viewer<0||peer?.GuestId is null||completedBoardSeats[viewer].GuestId!=peer.GuestId)
            viewer=-1;
        return boardGame!.View(viewer) with
        {
            CompletedPlayers=completedBoardSeats.Select(seat=>seat.Name).ToArray(),
            CompletedViewer=viewer
        };
    }

    private void ChangeBoardSeat(Peer peer,RelayAction action)
    {
        if(!peers.Contains(peer)||peer.GuestId is null)return;
        int guestIndex=guests.FindIndex(guest=>guest.GuestId==peer.GuestId&&guest.Seat==peer.Role);
        if(guestIndex<0)return;
        if(retired||tournament||boardGame is not {Finished:true}||action.Seq!=rack)
        {
            peer.Out.Writer.TryWrite(new("rejected",Frame:latest,Error:"Board game seats can change between games."));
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
            Note($"{guest.Name} took seat {seat+1} for the next game.");
        }
        lastSeen=DateTimeOffset.UtcNow;
        Publish();
    }
}
