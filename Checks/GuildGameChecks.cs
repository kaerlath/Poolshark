using Poolshark.Core;

static class GuildGameChecks
{
    private sealed class Dice(params int[] values):Random
    {
        private readonly Queue<int> rolls=new(values);
        public override int Next(int minValue,int maxValue)=>rolls.Count==0?minValue:rolls.Dequeue();
    }

    private static void Check(bool condition,string detail)
    {
        if(!condition)throw new Exception(detail);
    }

    private static void Move(BoardGame game,int seat,string kind,int value=0,GuildTrade? trade=null)
    {
        Check(game.Apply(seat,new(kind,value,Trade:trade),out string error),$"Guild & Gild {kind}: {error}");
    }

    private static void RollTo(BoardGame game,int seat,int expected)
    {
        Move(game,seat,"roll");
        var view=game.View(seat).Guild!;
        Check(view.Routes[0][^1]==expected&&view.Routes[0].Length==view.Dice.Sum(),"Outer route follows the rolled distance");
        Move(game,seat,"route");
    }

    public static void Run()
    {
        Check(BoardGame.GuildSpaces.Count==74&&BoardGame.GuildSpaces.Select(s=>(s.X,s.Y)).Distinct().Count()==74,
            "Guild board covers two distinct rings and two connectors");
        Check(!new MatchOptions(BoardGame:BoardGameKind.Guild,BoardSeats:5).Valid,"Guild rooms cap at four");
        var fae=new BoardGame(BoardGameKind.Guild,2,12,new Dice(3,3,4,4,2,2,3,3));
        RollTo(fae,0,6);
        Move(fae,0,"buy");Move(fae,0,"end");
        RollTo(fae,0,14);
        Move(fae,0,"buy");Move(fae,0,"end");
        Move(fae,0,"roll");
        Check(fae.View(-1).Guild is {Actor:1,Detained:[3,0],Position:[22,0]},"Third doubles detain the roller");
        RollTo(fae,1,6);
        Move(fae,1,"concede");
        Check(fae.Finished,"A concession can finish the game");

        var game=new BoardGame(BoardGameKind.Guild,3,8,new Dice(2,4,3,6,2,4,4,5));
        RollTo(game,0,6);
        Move(game,0,"buy");Move(game,0,"end");
        RollTo(game,1,9);
        Move(game,1,"buy");Move(game,1,"end");
        var trade=new GuildTrade(0,1,9,20,[6]);
        Move(game,0,"offer",trade:trade);
        Check(game.View(2).Guild!.Trade is null&&game.View(1).Guild!.Trade is {Buyer:0},"Trade terms are private");
        Check(!game.Apply(2,new("accept"),out _),"Outsider cannot accept the offer");
        Move(game,1,"accept");
        var accepted=game.View(-1).Guild!;
        Check(accepted.Deeds[6].Owner==1&&accepted.Deeds[9].Owner==0&&accepted.Gold[1]==900-125+20,
            "Accept transfers both deeds and gold");
        RollTo(game,2,6);
        Check(game.View(-1).Guild!.Gold[2]==884,"Landing on a rival deed charges rent");
        Move(game,2,"end");
        RollTo(game,0,15);
        Move(game,0,"auction");Move(game,0,"bid",70);Move(game,1,"pass-bid");Move(game,2,"pass-bid");
        Check(game.View(-1).Guild!.Deeds[15].Owner==0,"Auction settles after other bidders pass");
        Console.WriteLine("PASS Guild & Gild routes, Fae Ring, private trades, rent and auctions");
    }
}
