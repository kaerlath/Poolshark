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
        Check(ap.Poker?.Hole is {Length:2} ac&&bp.Poker?.Hole is {Length:2} bc&&!ac.Intersect(bc).Any(),"Distinct private recipient snapshots");
        var joined=room.Claim("C",false)!;
        var third=room.Join(2,joined.GuestId,pokerAware:true)!;
        Check(Latest(third).Frame!.Poker is {Hand:1,Hole:null},"Mid-hand arrival waits");
        room.Leave(second);second=room.Join(1,b.GuestId,true,pokerAware:true)!;
        Check(Latest(second).Frame!.Poker!.Hole!.SequenceEqual(bp.Poker!.Hole!),"Reconnect restores only own cards");
        var current=Latest(first).Frame!;
        room.Act(first,new("poker-leave",current.Seq));
        var end=Latest(observer).Frame!.Poker!;
        Check(end.Street==PokerStreet.Complete&&end.Result.Contains("B"),"Leave folds and hand settles");
        Check(Latest(first).CurrentSeat==-1,"Former player becomes spectator");
        Check(room.Claim("D",false)!.Seat==0,"Released seat is reusable");
        room.Close();
        Console.WriteLine("PASS Hold'em ranking, side pots, ten-seat bots, private snapshots, join, leave and reconnect");
    }
}
