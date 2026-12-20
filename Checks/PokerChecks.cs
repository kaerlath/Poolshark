using Poolshark.Core;

static class PokerChecks
{
    static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
    static RelayNotice Latest(Peer p)
    {
        RelayNotice? n=null;
        while(p.Out.Reader.TryRead(out var message))n=message;
        return n??throw new Exception("No frame");
    }
    public static async Task Run()
    {
        Check(PokerRank.Best([12,0,1,2,3])>PokerRank.Best([6,19,32,45,12]),"Wheel straight flush beats quads");
        Check(PokerRank.Best([12,0,1,2,3])<PokerRank.Best([0,1,2,3,4]),"Wheel is five-high");
        var game=new Holdem();
        game.Sit(0,"Short",100);game.Sit(1,"Large",500);game.Sit(2,"Medium",300);
        Check(game.Deal(fixedDeck:Enumerable.Range(0,52).ToArray()),"Deal");
        Check(game.Button==0&&game.Actor==0,"Three-way positions");
        Check(game.Act(0,PokerMove.RaiseTo,100)&&game.Act(1,PokerMove.RaiseTo,300)&&game.Act(2,PokerMove.Call),"Three-way all-in");
        var v=game.View(-1);
        Check(v.Street==PokerStreet.Complete&&v.Board.Length==5&&v.Seats.Sum(s=>s?.Stack??0)==900&&v.Result!="","Side pots and chip conservation");
        game=new();game.Sit(0,"Short",35);game.Sit(1,"Blind",500);game.Sit(2,"Opener",500);
        Check(game.Deal(),"Another deal");
        Check(game.Act(0,PokerMove.RaiseTo,35)&&game.Act(1,PokerMove.Call)&&game.Act(2,PokerMove.Call),"Short raise remains legal only as all-in");
        Check(game.View(-1).Street==PokerStreet.Flop,"Short all-in progresses");
        for(int seed=0;seed<5;seed++)
        {
            game=new();for(int i=0;i<10;i++)game.Sit(i,i.ToString(),500);
            var random=new Random(seed);
            for(int hand=0;hand<3&&game.Deal();hand++)
            {
                int actions=0;
                while(game.Actor>=0&&actions++<150)
                {
                    v=game.View(game.Actor);var (move,target)=PokerBot.Choose(v,(ComputerSkill)(game.Actor%3),random);
                    Check(game.Act(game.Actor,move,target),"Bot stays legal");
                }
                v=game.View(-1);
                Check(game.Street==PokerStreet.Complete&&v.Seats.Sum(s=>s?.Stack??0)==5000,"Ten-player bots finish and conserve chips");
            }
        }
        var entrants=Enumerable.Range(0,50).Select(i=>new PokerTournamentSeating.Entrant(i.ToString(),i/10,i%10,2000)).ToArray();
        var start=PokerTournamentSeating.Balance(entrants);
        Check(start.Tables.Length==5&&start.Moves.Length==0,"50-player start");
        var survivors=entrants.Select((e,i)=>i%5==0?e:e with {Chips=0}).ToArray();
        var final=PokerTournamentSeating.Balance(survivors);
        Check(final.FinalTable&&final.Winner is null&&final.Moves.Length==8&&final.WatchRedirects.Count==4
            &&final.WatchRedirects.Values.All(id=>id==final.Tables.Single()),"Final ten consolidate into one table");
        Check(final.Moves.All(m=>m.Chips==2000)&&final.Moves.Select(m=>m.ToSeat).Distinct().Count()==8,"Migration preserves stacks and unique chairs");
        var winner=PokerTournamentSeating.Balance(entrants.Select((e,i)=>e with {Chips=i==49?100000:0}).ToArray());
        Check(winner.Winner=="49","Only one funded player wins");
        using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var room=new Room(["one","two"],"watch",cancel.Token,"Poker",new(Poker:4));
        var a=room.Claim("A",false,owner:true)!;var b=room.Claim("B",false)!;var w=room.Claim("Observer",true)!;
        Check(room.Join(-1,w.GuestId) is null,"Legacy client rejected");
        var observer=room.Join(-1,w.GuestId,pokerAware:true)!;
        var first=room.Join(0,a.GuestId,pokerAware:true)!;
        var second=room.Join(1,b.GuestId,pokerAware:true)!;
        await Task.Delay(220,cancel.Token);
        var pub=Latest(observer).Frame!;
        var ap=Latest(first).Frame!;
        var bp=Latest(second).Frame!;
        Check(pub.Poker is {Hand:1,Actor:0,Hole:null}&&pub.Poker.Seats.All(s=>s?.Revealed is null),"No private cards in spectator view");
        Check(pub.Poker?.ActionMs is >40_000 and <=45_000&&ap.Poker?.ActionMs is >40_000 and <=45_000,"Relay exposes the 45-second play timer to players and spectators");
        Check(ap.Poker?.Hole is {Length:2} ac&&bp.Poker?.Hole is {Length:2} bc&&!ac.Intersect(bc).Any(),"Distinct private recipient snapshots");
        var joined=room.Claim("C",false)!;
        var third=room.Join(2,joined.GuestId,pokerAware:true)!;
        Check(Latest(third).Frame!.Poker is {Hand:1,Hole:null},"Mid-hand arrival waits");
        room.Leave(second);second=room.Join(1,b.GuestId,true,pokerAware:true)!;
        Check(Latest(second).Frame!.Poker!.Hole!.SequenceEqual(bp.Poker!.Hole!),"Reconnect restores only own cards");
        var current=Latest(first).Frame!;
        room.Act(first,new("poker-leave",current.Seq));
        var end=Latest(observer).Frame!.Poker!;
        Check(end.Street==PokerStreet.Complete&&end.ActionMs is null&&end.Result.Contains("B"),"Leave folds and hand settles");
        Check(Latest(first).CurrentSeat==-1,"Former player becomes spectator");
        room.Act(observer,new("poker-sit",Latest(third).Frame!.Seq,Poker:new(PokerMove.Check,3)));
        var seated=Latest(observer);
        Check(seated.CurrentSeat==3&&seated.Frame!.Poker!.Seats[3]?.Name=="Observer","Spectator takes specific chair in place");
        Check(room.Claim("D",false)!.Seat==0,"Released seat is reusable");
        room.Close();
        var botRoom=new Room(["a","b"],"view",cancel.Token,"Mixed",new(Poker:2,PokerBots:1));
        var host=botRoom.Claim("Human",false,owner:true)!;
        var human=botRoom.Join(0,host.GuestId,pokerAware:true)!;
        var guest=botRoom.Claim("Second human",true)!;
        var watchBot=botRoom.Join(-1,guest.GuestId,pokerAware:true)!;
        await Task.Delay(200,cancel.Token);
        var botTable=Latest(watchBot).Frame!;
        Check(botTable.Poker is {Hand:1,Hole:null}&&botTable.Poker.Seats[1] is {Bot:true},"Online bot starts with one human");
        botRoom.Act(watchBot,new("poker-sit",botTable.Seq,Poker:new(PokerMove.Check,1)));
        var reservation=Latest(watchBot).Frame!;
        Check(watchBot.Role==1&&reservation.Poker is {Hole:null,Hand:1},"Human reserves bot chair without bot cards");
        botRoom.Act(watchBot,new("poker-act",reservation.Seq,Poker:new(PokerMove.Fold)));
        await Task.Delay(95,cancel.Token);
        botRoom.Act(human,new("poker-act",Latest(human).Frame!.Seq,Poker:new(PokerMove.Fold)));
        await Task.Delay(5850,cancel.Token);
        var replaced=Latest(watchBot).Frame!;
        Check(replaced.Poker is {Hand:2,Hole.Length:2}&&replaced.Poker.Seats[1] is {Name:"Second human",Bot:false},"Human replaces bot only at next deal");
        botRoom.Close();
        Console.WriteLine("PASS Hold'em ranking, side pots, ten-seat bots, private snapshots, join, leave and reconnect");
    }
}




