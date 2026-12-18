using Poolshark.Core;
static class ClassicGamesChecks
{
    private static void Require(bool ok,string message){if(!ok)throw new Exception(message);}
    private static void Move(BoardGame g,BoardMove move){Require(g.Apply(g.Turn,move,out var error),move.Kind+": "+error);}
    public static void Run()
    {
        var chess=new BoardGame(BoardGameKind.Crowns,2);
        Require(chess.View(0).Classic!.Legal.Length==20,"Chess initial legal moves");
        foreach(var (a,b) in new[]{(53,45),(12,28),(54,38),(3,39)})Move(chess,new("chess-move",a,Color:b));
        Require(chess.Finished&&chess.View(-1).Winners.SequenceEqual(new[]{1}),"Fool's mate");
        var four=new BoardGame(BoardGameKind.AetherFour,2);
        foreach(int c in new[]{0,1,0,1,0,1,0})Move(four,new("four-drop",c));
        Require(four.Finished&&four.View(-1).Classic!.WinnersLine.Length==4,"Four in a row");
        var fleet=new BoardGame(BoardGameKind.Airship,2);
        Require(fleet.View(-1).Fleet!.OwnFleet is null,"Spectator fleet privacy");
        Move(fleet,new("fleet-ready"));Move(fleet,new("fleet-ready"));
        var enemy=1-fleet.Turn;var target=fleet.View(enemy).Fleet!.OwnFleet![0].Cell;
        Move(fleet,new("fleet-fire",target));
        Require(fleet.View(-1).Fleet!.Shots[enemy][target]==2,"Fleet hit");
        var race=new BoardGame(BoardGameKind.Wyrms,4);
        Move(race,new("wyrm-token",11));Move(race,new("wyrm-roll"));
        Require(race.View(-1).Wyrms!.Roll is >=1 and <=6&&race.View(-1).Wyrms!.Tokens[0]==11,"Relay dice and tokens");
        var random=new Random(421);
        foreach(var kind in new[]{BoardGameKind.Airship,BoardGameKind.CrystalKings,BoardGameKind.AetherFour,BoardGameKind.Phantom,BoardGameKind.Wyrms})
        {
            var game=new BoardGame(kind,kind==BoardGameKind.Phantom?4:2);
            for(int i=0;i<2000&&!game.Finished;i++)
            {
                if(kind==BoardGameKind.Phantom)
                {
                    var p=game.View(-1).Phantom!;
                    if(p.Trail.LastOrDefault()?.Sighting is null)Require(p.Locations[p.PhantomSeat]==-1,"Phantom position leaked");
                }
                Move(game,game.ChooseBotMove(ComputerSkill.Intermediate,random));
            }
            Require(game.Finished,$"{kind} failed to finish");
            Console.WriteLine($"{kind} completed");
        }
        Console.WriteLine("All classic game checks passed.");
    }
}
