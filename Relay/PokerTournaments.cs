using Poolshark.Core;

internal sealed partial class Tournaments
{
    private IResult PokerViewFor(Event e,int entrant)
    {
        GuestTicket? seat=null;
        if(entrant>=0&&!e.Cancelled&&e.PokerWinner is null)
            e.PokerSeats.TryGetValue(e.Players[entrant].Id,out seat);
        return Results.Ok(new TournamentView(Summary(e),e.Players.Select(p=>p.Name).ToArray(),
            e.PokerTables.Select(t=>new BracketMatch(t.Key+1,e.PokerTables.Count==1?"Final table":$"Table {t.Key+1}",
                $"{t.Value.Room.PokerStacks().Count(s=>s.Chips>0)} remaining",e.Request.Options.Variant.Title(),t.Value.Code,e.PokerWinner,e.PokerWinner is not null)).ToArray(),
            e.PokerWinner,seat,e.Cancelled));
    }

    private void AdvancePoker(Event e,DateTimeOffset now)
    {
        if(e.PokerWinner is not null||e.Players.Count<e.Request.Size)return;
        if(e.PokerStarted is null)
        {
            int limit=e.Request.Options.Variant.Limit();int needed=(e.Players.Count+limit-1)/limit;
            if(rooms.Count+needed>32)return;
            for(int t=0;t<needed;t++)
            {
                string code=Tokens.New(8);
                var room=new Room([Tokens.New(),Tokens.New()],Tokens.New(),stop,$"{e.Title} / Table {t+1}",
                    e.Request.Options with {Poker=limit},tournament:true);
                if(!rooms.TryAdd(code,room))throw new InvalidOperationException("Tournament room ID collision.");
                e.PokerTables.Add(t,(code,room));
            }
            for(int i=0;i<e.Players.Count;i++)
            {
                var entrant=e.Players[i];var table=e.PokerTables[i%needed];
                var guest=table.Room.AddPokerEntrant(entrant.Id,entrant.Name,i/needed,2000);
                e.PokerSeats[entrant.Id]=guest.Ticket(table.Code) with {Poker=true};
            }
            e.PokerStarted=now;
            return;
        }
        if(!e.PokerTables.Values.All(t=>t.Room.PokerBoundary))return;
        var names=e.Players.ToDictionary(p=>p.Id,p=>p.Name);
        var entrants=e.PokerTables.SelectMany(t=>t.Value.Room.PokerStacks().Select(s=>
            new PokerTournamentSeating.Entrant(s.Id,t.Key,s.Seat,s.Chips))).ToArray();
        var plan=PokerTournamentSeating.Balance(entrants,e.Request.Options.Variant.Limit());
        foreach(var busted in entrants.Where(s=>s.Chips==0))
        {
            e.PokerTables[busted.Table].Room.UnseatPokerEntrant(busted.Id);
            e.PokerSeats.Remove(busted.Id);
        }
        if(plan.Winner is string winner)
        {
            e.PokerWinner=names[winner];e.Expires=now.AddMinutes(30);
            return;
        }
        foreach(var move in plan.Moves)e.PokerTables[move.FromTable].Room.UnseatPokerEntrant(move.Id);
        foreach(var move in plan.Moves)
        {
            var dest=e.PokerTables[move.ToTable];
            var guest=dest.Room.AddPokerEntrant(move.Id,names[move.Id],move.ToSeat,move.Chips);
            var ticket=guest.Ticket(dest.Code) with {Poker=true};
            e.PokerSeats[move.Id]=ticket;
            e.PokerTables[move.FromTable].Room.PokerRedirect(move.Id,ticket);
        }
        foreach(var (from,to) in plan.WatchRedirects)
        {
            var old=e.PokerTables[from];var dest=e.PokerTables[to];
            foreach(var watcher in old.Room.ClosePokerForMoves())
            {
                var guest=dest.Room.ReservePokerWatcher(watcher.Name);
                old.Room.PokerRedirect(watcher.Id,guest.Ticket(dest.Code) with {Poker=true});
            }
            e.PokerRetired.Add(old.Code);e.PokerTables.Remove(from);
        }
        if(e.PokerRound==0)
        {
            int connected=e.PokerTables.Values.Sum(t=>t.Room.PokerConnectedCount);
            if(connected>0)e.PokerFirstPeer??=now;
            if(connected<entrants.Count(s=>s.Chips>0)&&(e.PokerFirstPeer is null||now-e.PokerFirstPeer<TimeSpan.FromSeconds(60)))return;
        }
        e.Expires=now.AddHours(4);
        int blind=20<<Math.Min(e.PokerRound/5,10);
        e.PokerRound++;
        foreach(var table in e.PokerTables.Values)table.Room.DealPokerTournament(blind);
    }
}
