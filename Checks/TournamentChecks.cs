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
        foreach(int size in new[]{4,8})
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
        Console.WriteLine("PASS 4/8 single and double brackets, reset, authoritative advancement, private seat tickets, forfeit and feed");
    }
}
