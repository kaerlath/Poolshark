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
        for(int seats=2;seats<=8;seats++)
        {
            Check(new MatchOptions(BoardGame:BoardGameKind.Guild,BoardSeats:seats).Valid,$"Guild accepts {seats} seats");
            var sized=new BoardGame(BoardGameKind.Guild,seats);
            var view=sized.View(-1).Guild!;
            Check(view.Gold.Length==seats&&view.Position.Length==seats&&view.Tokens!.Distinct().Count()==seats,
                "Every merchant has gold, a position and an independent figurine");
        }
        Check(!new MatchOptions(BoardGame:BoardGameKind.Guild,BoardSeats:1).Valid&&
            !new MatchOptions(BoardGame:BoardGameKind.Guild,BoardSeats:9).Valid,"Guild rooms are limited to two through eight");
        var crowded=new BoardGame(BoardGameKind.Guild,8,8,new Dice(2,4));
        RollTo(crowded,0,6);
        Move(crowded,0,"auction");
        for(int seat=0;seat<8;seat++)
        {
            Check(crowded.ActionSeat==seat,$"All eight merchants get auction turns: {seat}");
            Move(crowded,seat,"bid",10+seat*10);
        }
        for(int seat=0;seat<7;seat++)Move(crowded,seat,"pass-bid");
        Check(crowded.View(-1).Guild!.Deeds[6].Owner==7,"Eighth merchant can win the auction");
        Move(crowded,0,"offer",trade:new GuildTrade(0,7,6,100,[]));
        Check(crowded.View(7).Guild!.Trade is {Seller:7}&&crowded.View(5).Guild!.Trade is null,"High-seat trades remain private");
        Move(crowded,7,"accept");
        Check(crowded.View(-1).Guild!.Deeds[6].Owner==0,"High-seat trade settles correctly");
        Move(crowded,0,"end");
        Check(crowded.Turn==1,"Turn returns to the proper next merchant");
        var bots=new BoardGame(BoardGameKind.Guild,8,8);
        var rng=new Random(1482);
        var actors=new HashSet<int>();
        for(int step=0;step<3000&&!bots.Finished;step++)
        {
            int seat=bots.ActionSeat;actors.Add(seat);
            Check(bots.Apply(seat,bots.ChooseBotMove(ComputerSkill.Intermediate,rng),out _),"Eight-seat CPU takes a legal turn");
        }
        Check(bots.Finished&&actors.Count==8&&bots.View(-1).Winners.Length>0,"Eight-seat computer game completes with all merchants");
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
