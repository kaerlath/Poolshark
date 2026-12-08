using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Poolshark.Core;

static class TournamentChecks
{
    static void Require(bool condition,string message) { if(!condition) throw new Exception(message); }
    static T Read<T>(IResult result)=>result is IValueHttpResult {Value:T data}?data:
        throw new Exception($"Expected {typeof(T).Name}, got {result.GetType().Name}");
    public static void Run()
    {
        var random=new Random(117);
        foreach(int size in new[]{4,8,16})
        foreach(var format in Enum.GetValues<Elimination>())
        {
            bool reset=false,noReset=false;
            for(int trial=0;trial<300;trial++)
            {
                var bracket=new Bracket(size,format);
                int[] losses=new int[size];
                int resolved=0,limit=format==Elimination.Single?1:2;
                while(bracket.Champion is null)
                {
                    var eligible=Enumerable.Range(0,bracket.Pairs.Count).Where(i=>bracket.Pairs[i].Winner is null&&
                        bracket.Player(bracket.Pairs[i].Left) is not null&&bracket.Player(bracket.Pairs[i].Right) is not null).ToArray();
                    Require(eligible.Length>0&&resolved<size*2,"bracket must progress without cycling");
                    var active=new HashSet<int>();
                    foreach(var i in eligible)
                    {
                        var match=bracket.Pairs[i];
                        Require(active.Add(bracket.Player(match.Left)!.Value)&&active.Add(bracket.Player(match.Right)!.Value),
                            "one active match per player");
                    }
                    int number=eligible[random.Next(eligible.Length)],side=random.Next(2);
                    var p=bracket.Pairs[number];
                    var a=bracket.Player(p.Left)!.Value; var b=bracket.Player(p.Right)!.Value;
                    Require(a!=b&&losses[a]<limit&&losses[b]<limit,"no self match or eliminated player");
                    if(p.Label=="Grand final")
                        Require(losses[a]==0&&losses[b]==1,"grand finalists enter with the right loss count");
                    if(p.Label=="Grand final reset")
                        Require(losses[a]==1&&losses[b]==1,"reset only after winners finalist suffers a loss");
                    Require(bracket.Resolve(number,side)&&!bracket.Resolve(number,side^1),"results apply once");
                    losses[side==0?b:a]++;
                    resolved++;
                }
                int champion=bracket.Champion.Value;
                Require(losses[champion]<limit&&losses.Where((_,i)=>i!=champion).All(x=>x==limit),"only champion remains eligible");
                if(format==Elimination.Single) Require(resolved==size-1,"single-elimination match count");
                else
                {
                    Require(resolved==(size*2-2)+losses[champion],"double-elimination match count");
                    reset|=losses[champion]==1; noReset|=losses[champion]==0;
                }
            }
            if(format==Elimination.Double) Require(reset&&noReset,"both grand final paths covered");
        }
        Require(new MatchOptions(Break:BreakChoice.First).Breaker(2)==0&&new MatchOptions(Break:BreakChoice.Second).Breaker(1)==1&&
            new MatchOptions().Breaker(2)==1&&new MatchOptions().Breaker(3)==0,"fixed and alternating break order");
        Require(Enumerable.Range(0,64).Select(i=>new MatchOptions(Break:BreakChoice.Random).Breaker(i)).Distinct().Count()==2,"random breaker can choose both sides");
        using var life=new CancellationTokenSource();
        var rooms=new ConcurrentDictionary<string,Room>();
        var events=new Tournaments(rooms,life.Token);
        var tickets=new[]{Read<TournamentTicket>(events.Create(new("Alice","Cup"))),null!,null!,null!};
        string code=tickets[0].Code;
        for(int i=1;i<4;i++) tickets[i]=Read<TournamentTicket>(events.Enter(code,new($"Player {i+1}")));
        Require(rooms.Count==2,"first-round tables are opened on full registration");
        var spectator=Read<TournamentView>(events.Get(code,null));
        Require(spectator.Seat is null&&spectator.Matches.Count(m=>m.Table is not null)==2,"public bracket never returns seat credentials");
        TournamentView View(TournamentTicket t)=>Read<TournamentView>(events.Get(t.Code,"Bearer "+t.Token));
        var seats=tickets.Select(t=>View(t).Seat!).ToArray();
        Require(seats.All(x=>x is not null)&&seats.Select(x=>x.Token).Distinct().Count()==4,"all players receive distinct reserved tickets");
        Require(events.Cancel(code,"Bearer "+tickets[1].Token) is IStatusCodeHttpResult { StatusCode:401 },"non-organizer cannot cancel");
        foreach(var group in seats.GroupBy(t=>t.Code))
        {
            var room=rooms[group.Key];
            Require(room.Claim("Intruder",false) is null&&room.Claim("Viewer",true) is not null,"reserved room admits observers but not walk-in players");
            Require(room.Listing(group.Key)!.Options.Break==BreakChoice.Random,"tournament overrides break policy");
            var forfeit=group.First(t=>t.Seat==1);
            var p=room.Join(forfeit.Seat,forfeit.GuestId)!;
            RelayNotice? msg=null;
            while(p.Out.Reader.TryRead(out var current)) msg=current;
            room.Act(p,new("forfeit",msg!.Frame!.Seq));
            Require(room.TournamentOutcome.Winner==0,"authenticated forfeit updates authoritative result");
            while(p.Out.Reader.TryRead(out var current)) msg=current;
            Require(msg!.Frame!.Feed!.Any(entry=>entry.Text.Contains("forfeited"))&&msg.Frame.Feed!.Any(entry=>entry.Text.Contains("won the rack")),"forfeit and winner enter shared feed");
        }
        var final=Read<TournamentView>(events.Get(code,null));
        Require(final.Matches.Count(m=>m.Complete)==2&&final.Matches.Last().Table is not null,"semifinal winners assigned to final");
        Require(tickets.Select(t=>View(t).Seat).Count(t=>t is not null)==2,"eliminated players lose assignments");
        foreach(var room in rooms.Values) room.Close();
        ParallelSixteen(life.Token);
        DartsBracket(life.Token);
        Console.WriteLine("PASS 4/8/16 single and double brackets, reset, parallel assignments, table reuse, private seats and forfeit");
    }

    private static void DartsBracket(CancellationToken stop)
    {
        var rooms=new ConcurrentDictionary<string,Room>();
        var events=new Tournaments(rooms,stop);
        var organizer=Read<TournamentTicket>(events.Create(new("Organizer","Darts Cup",
            Options:new(Darts:DartDistance.Long),SupportsDarts:true)));
        var code=organizer.Code;
        Require(events.Enter(code,new("Older client")) is IStatusCodeHttpResult {StatusCode:409},"legacy entrant cannot register for darts");
        var tickets=new[]{organizer,Read<TournamentTicket>(events.Enter(code,new("A",SupportsDarts:true))),
            Read<TournamentTicket>(events.Enter(code,new("B",SupportsDarts:true))),Read<TournamentTicket>(events.Enter(code,new("C",SupportsDarts:true)))};
        TournamentView View(TournamentTicket t)=>Read<TournamentView>(events.Get(code,"Bearer "+t.Token));
        foreach(var ticket in tickets.Select(t=>View(t).Seat).OfType<GuestTicket>().Where(x=>x.Seat==1).ToArray())
        {
            var room=rooms[ticket.Code];
            var peer=room.Join(1,ticket.GuestId,dartsAware:true)!;
            Require(peer.Out.Reader.TryRead(out var msg)&&msg?.Frame is {Darts.Home:501,Options.Darts:DartDistance.Long,Tournament:true},
                "tournament assigns darts board and distance");
            room.Act(peer,new("forfeit",msg!.Frame!.Seq));
        }
        var final=View(organizer);
        Require(final.Summary.Game=="Darts 501"&&final.Matches.Count(m=>m.Complete)==2&&final.Matches.Last().Table is not null,
            "darts results advance the existing bracket");
        foreach(var room in rooms.Values) room.Close();
    }

    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset now=DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow()=>now;
        public void Advance(TimeSpan duration)=>now+=duration;
    }

    private static void ParallelSixteen(CancellationToken stop)
    {
        var rooms=new ConcurrentDictionary<string,Room>();
        var clock=new TestClock();
        var events=new Tournaments(rooms,stop,clock);
        var tickets=new List<TournamentTicket>{Read<TournamentTicket>(events.Create(new("Host","16-player Cup",16,Elimination.Double)))};
        var code=tickets[0].Code;
        for(int i=1;i<16;i++) tickets.Add(Read<TournamentTicket>(events.Enter(code,new($"Player {i+1}"))));
        TournamentView View(TournamentTicket player)=>Read<TournamentView>(events.Get(code,"Bearer "+player.Token));
        var firstRound=tickets.Select(t=>View(t).Seat!).ToArray();
        Require(firstRound.All(t=>t is not null)&&firstRound.GroupBy(t=>t.Code).Count()==8&&
            firstRound.GroupBy(t=>t.Code).All(g=>g.Count()==2),"all eight first-round tables open together");
        var first=firstRound.First(t=>t.Seat==1);
        Finish(first);
        var firstTable=first.Code;
        Require(rooms.ContainsKey(firstTable),"finished table retains a short result window");
        foreach(var t in firstRound.Where(t=>t.Seat==1&&t.Code!=firstTable)) Finish(t);
        var progress=View(tickets[0]);
        Require(progress.Matches.Count(m=>m.Complete)==8&&progress.Matches.Count(m=>!m.Complete&&m.Table is not null)==8,
            "four winners and four losers matches can proceed in parallel");
        clock.Advance(TimeSpan.FromSeconds(46));
        var retained=View(tickets[0]);
        Require(!rooms.ContainsKey(firstTable)&&rooms.Count==8&&retained.Matches.Take(8).All(m=>m.Complete&&m.Winner is not null),
            "completed tables release room capacity without losing bracket results");
        while(!retained.Summary.Finished)
        {
            var seats=tickets.Select(t=>View(t).Seat).OfType<GuestTicket>().Where(t=>t.Seat==1).ToArray();
            Require(seats.Length>0,"16-player tournament can keep advancing");
            foreach(var seat in seats) Finish(seat);
            clock.Advance(TimeSpan.FromSeconds(46));
            retained=View(tickets[0]);
        }
        Require(retained.Champion is not null&&retained.Matches.Count(m=>m.Complete)==30,"16-player double elimination awards one champion");
        clock.Advance(TimeSpan.FromSeconds(46));
        _=View(tickets[0]);
        Require(rooms.IsEmpty,"champion results remain after the last rooms retire");

        void Finish(GuestTicket ticket)
        {
            var room=rooms[ticket.Code];
            var p=room.Join(ticket.Seat,ticket.GuestId)!;
            Require(p.Out.Reader.TryRead(out var msg)&&msg?.Frame is not null,"reserved tournament seat receives a frame");
            room.Act(p,new("forfeit",msg!.Frame!.Seq));
            Require(room.TournamentOutcome.Winner==0,"assigned opponent receives the result");
        }
    }
}
