using Poolshark.Core;
static class CardChecks
{
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    public static void Run()
    {
        foreach(var kind in Enum.GetValues<BoardGameKind>().Where(BoardGame.IsCardGame))
        {
            for(int n=2;n<=BoardGame.MaximumBoardSeats(kind);n++)
            for(int trial=0;trial<10;trial++){
                var g=new BoardGame(kind,n);var rng=new Random(trial);
                for(int k=0;!g.Finished&&k<2000;k++){
                    var view=g.View(-1).CardTable!;
                    Check(view.Hand.Length==0&&view.FirstHand==null,"Private cards");
                    if(kind==BoardGameKind.Blackjack&&!view.Settled)Check(view.Center[1]==-1,"Hidden dealer");
                    var move=g.ChooseBotMove((ComputerSkill)(k%3),rng);
                    Check(g.Apply(g.Turn,move,out _),$"{kind} {move}");
                }
                Check(g.Finished&&g.View(-1).Winners.Length>0,$"Finish {kind}");
                if(kind==BoardGameKind.GoFish)Check(g.View(-1).Totals.Sum()==13,"Books");
            }
            Console.WriteLine($"PASS {kind} all seat counts");
        }
        foreach(var variant in Enum.GetValues<PokerGame>()){
            var rng=new Random(77);
            for(int trial=0;trial<45;trial++){
                int n=variant.Limit();var p=new Holdem(variant);
                for(int i=0;i<n;i++)Check(p.Sit(i,"Seat"+i,2000),"Sit");
                Check(p.Deal(),"Deal");
                for(int k=0;p.Actor>=0&&k<400;k++){
                    int i=p.Actor;var v=p.View(i);
                    var pub=p.View(-1);
                    Check(pub.Hole==null&&pub.Seats[i]!.Revealed is null or [-1,..],"Private poker cards");
                    var (move,target)=PokerBot.Choose(v,(ComputerSkill)(k%3),rng);
                    if(trial==0){move=v.Street==PokerStreet.Exchange?PokerMove.Exchange:v.ToCall>0?PokerMove.Call:PokerMove.Check;target=7;}
                    Check(p.Act(i,move,target),$"Act {variant} {v.Street} {move} {target}");
                }
                var result=p.View(-1);
                Check(p.Street==PokerStreet.Complete&&result.Seats.Sum(s=>s?.Stack??0)==2000*n,"Conservation");
                if(trial==0&&variant==PokerGame.SevenStud)Check(result.Board.Length==1,"Shared seventh");
            }
            Console.WriteLine($"PASS {variant} privacy, play and payouts");
        }
    }
}