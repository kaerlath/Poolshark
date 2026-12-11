using Poolshark.Core;

sealed partial class Room
{
    internal bool PokerBoundary
    {
        get { lock(gate)return !retired&&poker?.Street==PokerStreet.Complete; }
    }
    internal (string Id,int Seat,int Chips)[] PokerStacks()
    {
        lock(gate)
        {
            var v=poker!.View(-1);
            return guests.Where(g=>g.Seat>=0).Select(g=>(g.GuestId,g.Seat,v.Seats[g.Seat]?.Stack??0)).ToArray();
        }
    }
    internal Guest AddPokerEntrant(string id,string name,int seat,int chips)
    {
        lock(gate)
        {
            if(poker is null||!tournament||poker.Street!=PokerStreet.Complete||!poker.Sit(seat,name,chips))
                throw new InvalidOperationException("Tournament seat unavailable.");
            foreach(var previous in peers.Where(p=>p.GuestId==id).ToArray())RemoveSocket(previous,"tournament_reseated");
            guests.RemoveAll(g=>g.GuestId==id);
            pokerRedirects.Remove(id);
            var guest=new Guest(id,name,Tokens.New(),seat,CueStyle.Maple);
            guests.Add(guest);Publish();return guest;
        }
    }
    internal void UnseatPokerEntrant(string id)
    {
        lock(gate)
        {
            int i=guests.FindIndex(g=>g.GuestId==id&&g.Seat>=0);
            if(i<0)return;
            var guest=guests[i];
            poker!.Leave(guest.Seat);
            pokerAway.Remove(guest.Seat);
            guests[i]=guest with {Seat=-1};
            foreach(var peer in peers.Where(p=>p.GuestId==id))peer.Role=-1;
            Publish();
        }
    }
    internal void PokerRedirect(string id,GuestTicket destination)
    {
        lock(gate)
        {
            pokerRedirects[id]=destination;
            foreach(var peer in peers.Where(p=>p.GuestId==id))
                peer.Out.Writer.TryWrite(new("redirect",Redirect:destination));
        }
    }
    internal (string Id,string Name)[] ClosePokerForMoves()
    {
        lock(gate)
        {
            pokerRetired=true;
            return guests.Where(g=>g.Seat<0&&!pokerRedirects.ContainsKey(g.GuestId))
                .Select(g=>(g.GuestId,g.Name)).ToArray();
        }
    }
    internal Guest ReservePokerWatcher(string name)
    {
        lock(gate)
        {
            var guest=new Guest(Guid.NewGuid().ToString("N"),name,Tokens.New(),-1,CueStyle.Maple);
            guests.Add(guest);return guest;
        }
    }
    internal void DealPokerTournament(int bigBlind)
    {
        lock(gate) if(!retired&&!pokerRetired&&poker!.Deal(bigBlind))
        {ArmPoker();Publish();}
    }
    internal int PokerConnectedCount
    {
        get {lock(gate)return peers.Count(p=>p.Role>=0);}
    }
}
