using Poolshark.Core;
static class CardChecks
{
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);}
    public static void Run()
    {
        Check(PokerRank.Describe(PokerRank.Best([9,22,0,3,6]))=="a pair of Jacks","Pair label");
        Check(PokerRank.Describe(PokerRank.Best([4,17,30,12,25]))=="a full house, Sixes over Aces","Full house label");
        Check(PokerRank.Describe(PokerRank.Best([8,9,10,11,12]))=="a royal flush","Royal label");
        foreach(var game in new[]{PokerGame.Draw,PokerGame.FiveStud,PokerGame.SevenStud}){
        var folded=new Holdem(game);
        folded.Sit(0,"A",2000);folded.Sit(1,"B",2000);folded.Deal();
        Check(folded.Act(folded.Actor,PokerMove.Fold,0)&&folded.Result.EndsWith(" uncontested."),"Fold privacy");
        }
        for(int s=0;s<4;s++){
            int right=s*13+9,left=(3-s)*13+9,ace=s*13+12,other=(3-s)*13+12;
            Check(BoardGame.EuchreRank(right,s,s)>BoardGame.EuchreRank(left,s,s)&&BoardGame.EuchreRank(left,s,s)>BoardGame.EuchreRank(ace,s,s),"Bowers");
            Check(BoardGame.EuchreLegal([other,left],[ace],s).SequenceEqual([left])&&BoardGame.EuchreLegal([other,ace],[left],s).SequenceEqual([ace]),"Left follows and leads trump");
        }
        Check(BoardGame.EuchrePoints(2,true)==2&&BoardGame.EuchrePoints(3,true)==1&&BoardGame.EuchrePoints(5,false)==2&&BoardGame.EuchrePoints(5,true)==4,"Euchre scoring");
        var ec=new BoardGame(BoardGameKind.Euchre,4,rules:TrickRules.StickDealer);
        bool Move(BoardMove m)=>ec.Apply(ec.Turn,m,out _);
        for(int i=0;i<7;i++)Check(Move(new("pass")),"Pass");
        int suit=ec.View(-1).CardTable!.Trick!.Euchre!.UpCard/13;
        Check(!Move(new("pass"))&&!Move(new("name",suit))&&Move(new("name",(suit+1)%4,Alone:true)),"Stick dealer");
        for(int i=0;i<15;i++){
            var t=ec.View(ec.Turn).CardTable!.Trick!;
            Check(ec.Turn!=t.Euchre!.SittingOut&&Move(new("play",t.Legal.First())),"Lone hand");
        }
        Check(ec.View(-1).CardTable!.Settled&&Move(new("next")),"Lone review");
        ec=new BoardGame(BoardGameKind.Euchre,4);
        for(int i=0;i<8;i++)Check(Move(new("pass")),"Redeal");
        Check(ec.View(-1).CardTable!.Round==2&&Move(new("order")),"Dealer rotates");
        Check(ec.View(ec.Turn).CardTable!.Hand.Length==6&&ec.View(-1).CardTable!.Hand.Length==0&&!Move(new("discard",99)),"Private pickup");
        Check(BoardGame.ContractScore(6,8,9,false)==(-38,1)&&BoardGame.ContractScore(6,5,2,false)==(-60,2),"Contract and bag penalties");
        Check(!new MatchOptions(BoardGame:BoardGameKind.Spades,BoardSeats:3).Valid,"Require four");
        Check(!new MatchOptions(BoardGame:BoardGameKind.Hearts,BoardSeats:4,Rules:TrickRules.NoNil).Valid,"Unsupported rule");
        foreach(var kind in Enum.GetValues<BoardGameKind>().Where(BoardGame.IsCardGame))
        {
            for(int n=BoardGame.MinimumBoardSeats(kind);n<=BoardGame.MaximumBoardSeats(kind);n++)
            for(int trial=0;trial<10;trial++){
                var rules=kind switch { BoardGameKind.Hearts=>TrickRules.JackBonus|TrickRules.SubtractMoon|TrickRules.Short,BoardGameKind.Spades=>TrickRules.NoNil|TrickRules.NoBags|TrickRules.Short,_=>(TrickRules)0 };
                var g=new BoardGame(kind,n,rules:trial%2==0?rules:0);var rng=new Random(trial);
                for(int k=0;!g.Finished&&k<10000;k++){
                    var view=g.View(-1).CardTable!;
                    Check(view.Hand.Length==0&&view.FirstHand==null,"Private cards");
                    if(kind==BoardGameKind.Blackjack&&!view.Settled)Check(view.Center[1]==-1,"Hidden dealer");
                    if(BoardGame.TrickGame(kind)){
                        Check(view.Trick!.Legal.Length==0,"Spectator legal card leak");
                        Check(g.View(g.Turn).CardTable!.Hand.Length<=13,"Hand size");
                        Check(!g.Apply(g.Turn,new("play",99),out _),"Invalid card rejected");
                    }
                    var move=g.ChooseBotMove((ComputerSkill)(k%3),rng);
                    Check(g.Apply(g.Turn,move,out _),$"{kind} {move}");
                }
                Check(g.Finished&&g.View(-1).Winners.Length>0,$"Finish {kind}");
                if(kind is BoardGameKind.Spades or BoardGameKind.Euchre)Check(g.View(-1).Winners is [0,2] or [1,3],"Partnership victory");
                if(kind==BoardGameKind.GoFish)Check(g.View(-1).Totals.Sum()==13,"Books");
            }
            Console.WriteLine($"PASS {kind} all seat counts");
        }
        foreach(var game in new[]{BoardGameKind.Hearts,BoardGameKind.Spades,BoardGameKind.Euchre}){
            foreach(var level in Enum.GetValues<ComputerSkill>()){
                var rng=new Random(36);
                int deals=0;
                for(int repeat=0;repeat<12;repeat++){
                    var table=new BoardGame(game,4);
                    for(int actions=0;!table.Finished&&actions<12000;actions++){
                        var view=table.View(table.Turn).CardTable!;
                        var trick=view.Trick!;
                        if(trick.Phase==TrickPhase.Play){
                            if(view.Center.Length==0&&trick.Taken.Sum()==0&&game==BoardGameKind.Hearts)
                                Check(trick.Legal is [0],"Two of clubs must start");
                            if(trick.Euchre is {} e&&view.Center.Length>0){
                                bool Follows(int c)=>BoardGame.EuchreSuit(c,e.Trump)==BoardGame.EuchreSuit(view.Center[0],e.Trump);
                                Check(!view.Hand.Any(Follows)||trick.Legal.All(Follows),"Follow effective suit");
                            }else if(view.Center.Length>0&&view.Hand.Any(c=>c/13==view.Center[0]/13))
                                Check(trick.Legal.All(c=>c/13==view.Center[0]/13),"Follow suit");
                        }
                        if(view.Settled){
                            deals++;
                            Check(trick.Taken.Sum()==(game==BoardGameKind.Euchre?5:13),"Complete hand");
                            if(game==BoardGameKind.Hearts)Check(trick.Points.Sum()==26,"All penalties accounted for");
                        }
                        var move=table.ChooseBotMove(level,rng);
                        Check(table.Apply(table.Turn,move,out _),"Bot action");
                    }
                    Check(table.Finished,"Bot completion");
                    deals++;
                }
                Console.WriteLine($"PASS {game} {level}: 12 matches / {deals} hands");
            }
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
                if(trial==0&&variant!=PokerGame.Holdem){
                    foreach(var award in result.Result.Split(" · ")){
                        var winner=result.Seats.Single(s=>s!=null&&award.StartsWith(s.Name+" wins "));
                        var best=PokerRank.Best(winner!.Revealed!.Concat(result.Board).ToArray());
                        Check(award.EndsWith(" with "+PokerRank.Describe(best)+"."),$"{variant} showdown announcement");
                    }
                    Check(p.View(0).Result==result.Result,"Player and spectator announcements agree");
                }
                if(trial==0&&variant==PokerGame.SevenStud)Check(result.Board.Length==1,"Shared seventh");
            }
            Console.WriteLine($"PASS {variant} privacy, play and payouts");
        }
    }
}