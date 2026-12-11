using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Poolshark.Core;

static class PokerTournamentChecks
{
    static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
    static T Data<T>(IResult result)=>result is IValueHttpResult{Value:T value}?value:throw new Exception($"Expected {typeof(T).Name}");
    static RelayNotice[] Drain(Peer peer)
    {
        List<RelayNotice> list=[];
        while(peer.Out.Reader.TryRead(out var item))list.Add(item);
        return [..list];
    }
    public static void Run()
    {
        using var life=new CancellationTokenSource();
        var rooms=new ConcurrentDictionary<string,Room>();
        var events=new Tournaments(rooms,life.Token);
        var t0=Data<TournamentTicket>(events.Create(new("Owner","Poker test",12,Options:new(Poker:10),SupportsPoker:true)));
        var tickets=new[]{t0}.Concat(Enumerable.Range(1,11).Select(i=>Data<TournamentTicket>(
            events.Enter(t0.Code,new($"Entrant {i}",SupportsPoker:true))))).ToArray();
        TournamentView View(TournamentTicket? ticket=null)=>Data<TournamentView>(events.Get(t0.Code,ticket is null?null:"Bearer "+ticket.Token));
        var start=View();
        Check(start.Summary is {Poker:true,Started:true}&&start.Seat is null&&start.Matches.Length==2,"Tournament registration creates two tables, with no public seat ticket");
        var seats=tickets.Select(t=>View(t).Seat!).ToArray();
        Check(seats.GroupBy(s=>s.Code).All(g=>g.Count()==6)&&!seats.Any(s=>tickets.Any(t=>s.GuestId==t.Token)),"Balanced entry tables and no registration tokens used as public IDs");
        var source=seats.GroupBy(x=>x.Code).First();
        var dest=seats.GroupBy(x=>x.Code).Last();
        var origin=rooms[source.Key];
        var watcher=origin.Claim("Watcher",true)!;
        var watchPeer=origin.Join(-1,watcher.GuestId,pokerAware:true)!;
        var cut=source.Take(2).ToArray();
        foreach(var s in cut)origin.UnseatPokerEntrant(s.GuestId);
        var traveling=source.Skip(2).First();
        var travelingPeer=origin.Join(traveling.Seat,traveling.GuestId,pokerAware:true)!;
        var final=View();
        Check(final.Matches is [{Label:"Final table"}]&&final.Matches[0].Table==dest.Key,"Tables merge after enough eliminations");
        var playerMove=Drain(travelingPeer).LastOrDefault(n=>n.Redirect is not null)?.Redirect;
        var viewerMove=Drain(watchPeer).LastOrDefault(n=>n.Redirect is not null)?.Redirect;
        Check(playerMove is {Seat:>=0}&&playerMove.Code==dest.Key&&viewerMove is {Seat:-1}&&viewerMove.Code==dest.Key,"A player and spectator receive private redirect tickets");
        var landing=rooms[dest.Key];
        Check(landing.PokerStacks().Length==10&&landing.PokerStacks().All(s=>s.Chips==2000),"Final table preserves transferred stacks");
        Check(landing.Join(playerMove!.Seat,playerMove.GuestId,pokerAware:true) is not null&&
              landing.Join(-1,viewerMove!.GuestId,pokerAware:true) is not null,"Redirect tickets are accepted");
        var reconnect=origin.Join(-1,watcher.GuestId,resume:true,pokerAware:true);
        Check(reconnect is not null&&Drain(reconnect).Any(n=>n.Redirect==viewerMove),"Reconnecting to old room still redirects");
        foreach(var s in landing.PokerStacks().Skip(1))landing.UnseatPokerEntrant(s.Id);
        Check(View().Champion is not null,"Only final funded player is named champion");
        foreach(var r in rooms.Values)r.Close();
        Console.WriteLine("PASS poker tournament registrations, balanced tables, private tickets, stack transfers, spectator redirects and final winner");
    }
}
