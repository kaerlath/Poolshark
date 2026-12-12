using Poolshark.Core;

sealed partial class Room
{
    private bool OpenPokerSeat(int seat)=>!guests.Any(g=>g.Seat==seat)&&(poker!.Open(seat)||onlinePokerBots.ContainsKey(seat));
    private bool SeatPokerHuman(int seat,string name)=>onlinePokerBots.ContainsKey(seat)||poker!.Sit(seat,name,2000);

    private PokerView PokerSnapshot(int viewer)
    {
        // A human may have reserved a bot chair for the next hand. Until the
        // hand settles, that ticket must never receive the bot's private view.
        var v=poker!.View(onlinePokerBots.ContainsKey(viewer)?-1:viewer);
        foreach(int seat in onlinePokerBots.Keys)
            if(v.Seats[seat] is { } bot)
                v.Seats[seat]=bot with {Bot=!guests.Any(g=>g.Seat==seat)};
        return v with {ActionMs=v.Actor>=0?(int)Math.Clamp(pokerDeadline-Environment.TickCount64,0,int.MaxValue):null};
    }

    private bool RefreshPokerBots()
    {
        bool changed=false;
        foreach(int seat in onlinePokerBots.Keys.ToArray())
        {
            var guest=guests.FirstOrDefault(g=>g.Seat==seat);
            if(guest is null)
            {
                changed|=poker!.Refill(seat);
                continue;
            }
            poker!.Leave(seat);onlinePokerBots.Remove(seat);
            poker.Sit(seat,guest.Name,2000);changed=true;
        }
        if(!peers.Any(p=>p.Role>=0))return changed;
        for(int seat=0;seat<SeatCount&&onlinePokerBots.Count<match.Options.PokerBots;seat++)
        {
            if(!poker!.Open(seat)||guests.Any(g=>g.Seat==seat))continue;
            if(poker.Sit(seat,$"CPU {seat+1}",2000))
            {onlinePokerBots[seat]=(ComputerSkill)Random.Shared.Next(3);changed=true;}
        }
        return changed;
    }
}
