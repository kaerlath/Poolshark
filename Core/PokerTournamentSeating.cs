namespace Poolshark.Core;

// Between-hand seating planner. The event host must stop new deals until
// every source table in a move is at a hand boundary and commit the plan once.
public static class PokerTournamentSeating
{
    public sealed record Entrant(string Id,int Table,int Seat,int Chips);
    public sealed record SeatMove(string Id,int FromTable,int ToTable,int ToSeat,int Chips);
    public sealed record Plan(SeatMove[] Moves,IReadOnlyDictionary<int,int> WatchRedirects,int[] Tables,bool FinalTable,string? Winner);
    public static Plan Balance(IReadOnlyList<Entrant> entrants,int limit=10)
    {
        if(entrants.Count is <1 or >50||entrants.Any(e=>e.Seat is <0 or >9||e.Table<0||e.Chips<0)
            ||entrants.Select(e=>e.Id).Distinct(StringComparer.Ordinal).Count()!=entrants.Count
            ||entrants.Select(e=>(e.Table,e.Seat)).Distinct().Count()!=entrants.Count)
            throw new ArgumentException("Invalid tournament seating.");
        var live=entrants.Where(e=>e.Chips>0).ToArray();
        if(live.Length==0)throw new ArgumentException("No funded entrant remains.");
        var groups=entrants.GroupBy(e=>e.Table).OrderByDescending(g=>g.Count(e=>e.Chips>0)).ThenBy(g=>g.Key).ToArray();
        int count=(live.Length+limit-1)/limit;
        int[] keep=groups.Take(count).Select(g=>g.Key).ToArray();
        var destinations=keep.ToDictionary(id=>id,id=>live.Where(e=>e.Table==id).OrderBy(e=>e.Seat).ToList());
        var capacity=keep.Select((id,i)=>(id,limit:live.Length/count+(i<live.Length%count?1:0)))
            .ToDictionary(x=>x.id,x=>x.limit);
        var displaced=live.Where(e=>!destinations.ContainsKey(e.Table)).OrderBy(e=>e.Table).ThenBy(e=>e.Seat).ToList();
        foreach(int table in keep)
        {
            var members=destinations[table];
            while(members.Count>capacity[table]) { displaced.Add(members[^1]);members.RemoveAt(members.Count-1); }
        }
        var moves=new List<SeatMove>();
        foreach(var e in displaced)
        {
            int dest=keep.First(k=>destinations[k].Count<capacity[k]);
            int seat=Enumerable.Range(0,limit).First(n=>!destinations[dest].Any(p=>p.Seat==n));
            destinations[dest].Add(e with {Table=dest,Seat=seat});
            moves.Add(new(e.Id,e.Table,dest,seat,e.Chips));
        }
        var redirects=groups.Where(g=>!destinations.ContainsKey(g.Key)).ToDictionary(g=>g.Key,g=>
            moves.Where(m=>m.FromTable==g.Key).GroupBy(m=>m.ToTable).OrderByDescending(m=>m.Count())
                .ThenBy(m=>m.Key).Select(m=>m.Key).FirstOrDefault(keep[0]));
        return new(moves.ToArray(),redirects,keep,count==1,live.Length==1?live[0].Id:null);
    }
}
