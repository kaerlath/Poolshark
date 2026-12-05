namespace Poolshark.Core;

public sealed record SavedSeat(string Url,string Table,string Token,int Seat,bool Owner=false);

// Session-only. Watching or browsing never overwrites a player credential.
public sealed class SeatHistory
{
    private readonly List<SavedSeat> saved=[];
    public SavedSeat? Latest => saved.Count==0?null:saved[0];
    public SavedSeat? Find(string url,string table) => saved.Find(s=>Same(s,url,table));
    public void Forget(string url,string table)=>saved.RemoveAll(s=>Same(s,url,table));
    public void Remember(SavedSeat seat)
    {
        if(seat.Seat is not (0 or 1)) return;
        saved.RemoveAll(s=>Same(s,seat.Url,seat.Table));
        saved.Insert(0,seat);
        if(saved.Count>16) saved.RemoveAt(16);
    }
    private static bool Same(SavedSeat seat,string url,string table) =>
        string.Equals(seat.Url.Trim().TrimEnd('/'),url.Trim().TrimEnd('/'),StringComparison.OrdinalIgnoreCase) &&
        string.Equals(seat.Table,table,StringComparison.OrdinalIgnoreCase);
}


