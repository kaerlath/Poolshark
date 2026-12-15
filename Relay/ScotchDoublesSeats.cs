using Poolshark.Core;

sealed partial class Room
{
    private void ChangeDoublesSeat(Peer peer, RelayAction action)
    {
        if (!CanChangeDoublesSeats || !peers.Contains(peer) || peer.GuestId is null || retired)
            return;

        int guestIndex = guests.FindIndex(guest => guest.GuestId == peer.GuestId && guest.Seat == peer.Role);
        if (guestIndex < 0)
            return;

        var guest = guests[guestIndex];
        if (action.Kind == "doubles-sit")
        {
            if (peer.Role >= 0 || action.TargetSeat is not int seat || seat < 0 || seat >= SeatCount ||
                guests.Any(candidate => candidate.Seat == seat))
            {
                peer.Out.Writer.TryWrite(new("rejected", Frame: latest, Error: "That seat is no longer open."));
                return;
            }

            guests[guestIndex] = guest with { Seat = seat };
            peer.Role = seat;
            readySeats.Remove(seat);
            if (AllConnected)
            {
                clockArmed = true;
                awaitingReplacement = false;
            }
            Note($"{guest.Name} took Team {seat % 2 + 1}, seat {seat / 2 + 1}.");
        }
        else
        {
            if (peer.Role < 0)
                return;
            if (match.Table.Active)
            {
                peer.Out.Writer.TryWrite(new("rejected", Frame: latest, Error: "Wait for the balls to stop before standing up."));
                return;
            }

            readySeats.Remove(peer.Role);
            aim = null;
            guests[guestIndex] = guest with { Seat = -1 };
            peer.Role = -1;
            Note($"{guest.Name} stood up. Play waits for a replacement.");
            if (guest.Owner)
            {
                // Prefer a connected seated player. An offline seated player
                // can still manage the table after reconnecting.
                var successor = guests.Where(candidate => candidate.Seat >= 0)
                    .OrderByDescending(candidate => peers.Any(other => other.GuestId == candidate.GuestId))
                    .ThenBy(candidate => candidate.Seat)
                    .FirstOrDefault()
                    ?? guests.FirstOrDefault(candidate => candidate.GuestId != guest.GuestId &&
                        peers.Any(other => other.GuestId == candidate.GuestId));
                if (successor is not null)
                {
                    guests[guestIndex] = guests[guestIndex] with { Owner = false };
                    int next = guests.IndexOf(successor);
                    guests[next] = successor with { Owner = true };
                    Note($"{successor.Name} is now the table host.");
                }
            }
        }

        lastSeen = DateTimeOffset.UtcNow;
        Publish();
    }
}
