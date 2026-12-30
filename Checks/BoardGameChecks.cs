using Poolshark.Core;

static class BoardGameChecks
{
    private static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
    private static RelayNotice Last(Peer peer)
    {
        RelayNotice? last=null;
        while(peer.Out.Reader.TryRead(out var item))last=item;
        return last??throw new Exception("No board frame");
    }

    public static async Task Run()
    {
        Check(!new MatchOptions(BoardGame:BoardGameKind.CrosswordTiles,BoardSeats:5).Valid,"Crossword rejects fifth seat");
        Check(new MatchOptions(BoardGame:BoardGameKind.FiveDice,BoardSeats:6).Valid,"Five Dice supports six");
        Check(BoardGame.DiceBreakdown([0,8,12,12,15,18,25,12,25,30,40,null,24])==(65,35,156),"Five Dice 256 breakdown");
        Check(BoardGame.DiceBreakdown([null,8,9,12,15,18,40])==(62,0,40),"No bonus below 63");
        Check(BoardGame.DiceBreakdown([1,8,9,12,15,18,null])==(63,35,0),"Bonus at 63");
        Check(BoardGame.DiceScore([2,2,3,3,3],8)==25&&BoardGame.DiceScore([2,3,4,5,6],10)==40,"Dice scores");
        foreach(var gameKind in new[]{BoardGameKind.Spades,BoardGameKind.Hearts,BoardGameKind.Euchre}){
            var table=new Room(["a","b"],"trickWatch",CancellationToken.None,"Tricks",new(BoardGame:gameKind,BoardSeats:4,FlexibleBoardLobby:true,Rules:TrickRules.Short));
            var players=Enumerable.Range(0,4).Select(i=>{
                var user=table.Claim($"Guest {i}",false,owner:i==0)!;
                return table.Join(i,user.GuestId,boardAware:true,flexibleBoardAware:true,cardsAware:true)!;
            }).ToArray();
            var trickWatcher=table.Claim("Viewer",true)!;
            var trickWatch=table.Join(-1,trickWatcher.GuestId,boardAware:true,flexibleBoardAware:true,cardsAware:true)!;
            table.Act(players[0],new("board-start",Last(players[0]).Frame!.Session!.Rack));
            var frames=players.Select(x=>Last(x).Frame!).ToArray();
            Check(frames.SelectMany(f=>f.Board!.CardTable!.Hand).Distinct().Count()==(gameKind==BoardGameKind.Euchre?20:52),"Four unique private hands");
            Check(Last(trickWatch).Frame!.Board!.CardTable!.Hand.Length==0,"Watcher privacy");
            for(int j=0;j<8;j++){
                var frame=frames[0];int who=frame.Board!.Turn;
                var view=frames[who].Board!.CardTable!;
                Check(view.Hand.Length<=13&&view.Trick!.Goal==(gameKind==BoardGameKind.Spades?250:gameKind==BoardGameKind.Euchre?5:50),"Rules shared");
                var action=view.Trick!.Phase switch{
                    TrickPhase.Order=>new BoardMove("order"),
                    TrickPhase.Discard=>new BoardMove("discard",view.Hand[0]),
                    TrickPhase.Pass=>new BoardMove("pass-three",Choices:view.Hand.Take(3).ToArray()),
                    TrickPhase.Bid=>new BoardMove("bid",3),
                    _=>new BoardMove("play",view.Trick.Legal.First())};
                await Task.Delay(95); // Leave the relay's per-player action cooldown intact.
                table.Act(players[who],new("board-act",frame.Seq,Board:action));
                frames=players.Select(x=>Last(x).Frame!).ToArray();
                Check(Last(trickWatch).Frame!.Board!.CardTable!.Hand.Length==0,"Watcher cannot see pass");
            }
            Check(frames.All(f=>f.Board!.CardTable!.Trick!.LastCards.Length==4),"Shared trick");
            table.Close();
        }
        var flex=new Room(["a","b"],"view",CancellationToken.None,"Flexible",new(BoardGame:BoardGameKind.FiveDice,BoardSeats:6,FlexibleBoardLobby:true));
        var host=flex.Claim("Host",false,owner:true)!;
        var absent=flex.Claim("Absent",false)!;
        var guest2=flex.Claim("Second",false)!;
        var guest3=flex.Claim("Third",false)!;
        var hostPeer=flex.Join(0,host.GuestId,boardAware:true,flexibleBoardAware:true)!;
        Check(flex.Join(2,guest2.GuestId,boardAware:true)==null,"Legacy client cannot enter a flexible lobby");
        var p2=flex.Join(2,guest2.GuestId,boardAware:true,flexibleBoardAware:true)!;
        var before=Last(hostPeer).Frame!;
        Check(before.Session!.BoardLobby is {Recruiting:true,Connected:2,Capacity:6}&&before.Session.WaitingForPlayers,"Lobby waits for explicit start");
        flex.Act(p2,new("board-start",before.Session.Rack));
        var p3=flex.Join(3,guest3.GuestId,boardAware:true,flexibleBoardAware:true)!;
        before=Last(hostPeer).Frame!;
        Check(before.Session!.BoardLobby is {Recruiting:true,Connected:3},"Non-owner cannot start");
        flex.Act(hostPeer,new("board-start",before.Session.Rack));
        var begun=Last(hostPeer).Frame!;
        Check(begun.Session!.BoardLobby is {Recruiting:false,Capacity:6,Connected:3}&&begun.Board!.SeatCount==3&&begun.Options.BoardSeats==3&&p2.Role==1&&p3.Role==2,"Start compacts connected group into actual engine seats");
        Check(flex.Listing("test")!.AcceptingPlayers==false&&flex.Claim("Late",false)==null&&flex.Claim("Watcher",true)!=null,"Started match admits spectators only");
        p2.LastAction=long.MinValue;
        flex.Act(p2,new("board-act",begun.Seq,Board:new("concede")));
        var afterConcede=Last(hostPeer).Frame!;
        p3.LastAction=long.MinValue;
        flex.Act(p3,new("board-act",afterConcede.Seq,Board:new("concede")));
        var ended=Last(hostPeer).Frame!;
        Check(ended.Board!.Finished,"Flexible match finishes");
        hostPeer.LastAction=long.MinValue;
        flex.Act(hostPeer,new("board-reopen",ended.Session!.Rack));
        var reopened=Last(hostPeer).Frame!;
        Check(reopened.Session!.BoardLobby is {Recruiting:true,Capacity:6}&&flex.Claim("New player",false)!=null,"Same room reopens original capacity");
        flex.Close();
        Console.WriteLine("PASS flexible board lobby start, compact roster, spectator lock and reopen");
        var dice=new BoardGame(BoardGameKind.FiveDice,2);
        Check(!dice.Apply(1,new("roll"),out _)&&dice.Apply(0,new("roll"),out _),"Turn order");
        int[] original=dice.View(0).Dice!;
        Check(dice.Apply(0,new("roll",31),out _)&&dice.View(0).Dice!.SequenceEqual(original)&&dice.View(-1).DiceHeld==31,"Held dice persist");
        Check(dice.Apply(0,new("score",12),out _)&&dice.Turn==1&&dice.View(-1).Rolls==0&&dice.View(-1).DiceHeld==0,"Score advances turn");
        Check(dice.Apply(0,new("concede"),out _)&&dice.View(-1).Winners.SequenceEqual([1]),"Concede awards game");


        var styleA=new BoardDiceStyle(19,"random","elemental");
        var styleB=new BoardDiceStyle(4,"constellation","critical");
        foreach(var (kind,count,action) in new[]{
            (BoardGameKind.FiveDice,2,"roll"),(BoardGameKind.Guild,2,"roll"),
            (BoardGameKind.Mystery,3,"roll"),(BoardGameKind.BrightTrial,2,"trial-roll"),
            (BoardGameKind.Wyrms,2,"wyrm-roll")})
        {
            var game=new BoardGame(kind,count);
            Check(game.Apply(0,new(action,DiceStyle:styleA),out _),$"{kind} accepts a styled roll");
            var accepted=game.View(-1).DiceRoll!;
            Check(accepted.Seat==0&&accepted.Revision==game.View(0).ActionRevision&&accepted.Style==styleA&&
                accepted.Faces.All(face=>face is >=1 and <=6)&&game.View(1).DiceRoll==accepted,
                $"{kind} shares the roller, seed, appearance and accepted faces with every viewer");
        }
        var sharedDiceRoom=new Room(["a","b"],"view",CancellationToken.None,"Shared dice",new(BoardGame:BoardGameKind.FiveDice));
        var playerAGuest=sharedDiceRoom.Claim("First",false,owner:true)!;
        var playerBGuest=sharedDiceRoom.Claim("Second",false)!;
        var viewerGuest=sharedDiceRoom.Claim("Viewer",true)!;
        var firstPeer=sharedDiceRoom.Join(0,playerAGuest.GuestId,boardAware:true)!;
        var secondPeer=sharedDiceRoom.Join(1,playerBGuest.GuestId,boardAware:true)!;
        var spectator=sharedDiceRoom.Join(-1,viewerGuest.GuestId,boardAware:true)!;
        var initial=Last(spectator).Frame!;
        sharedDiceRoom.Act(firstPeer,new("board-act",initial.Seq,Board:new("roll",DiceStyle:styleA)));
        var firstRoll=Last(spectator).Frame!;
        Check(firstRoll.Board!.DiceRoll is {Seat:0,Style:var firstStyle}&&firstStyle==styleA&&
            Last(firstPeer).Frame!.Board!.DiceRoll==firstRoll.Board.DiceRoll&&
            Last(secondPeer).Frame!.Board!.DiceRoll==firstRoll.Board.DiceRoll,"All peers receive the same accepted roll");
        var wireRoll=System.Text.Json.JsonSerializer.Deserialize<BoardDiceRoll>(
            System.Text.Json.JsonSerializer.Serialize(firstRoll.Board.DiceRoll,Wire.Json),Wire.Json)!;
        Check(wireRoll.Style==styleA&&wireRoll.Seed==firstRoll.Board.DiceRoll!.Seed&&
            wireRoll.Faces.SequenceEqual(firstRoll.Board.DiceRoll.Faces),"Appearance, seed and faces survive relay serialization");
        firstPeer.LastAction=long.MinValue;
        sharedDiceRoom.Act(firstPeer,new("board-act",firstRoll.Seq,Board:new("score",12,DiceStyle:styleB)));
        var scored=Last(spectator).Frame!;
        Check(scored.Board!.DiceRoll==firstRoll.Board.DiceRoll,"Scoring cannot rewrite the prior roll's appearance");
        secondPeer.LastAction=long.MinValue;
        sharedDiceRoom.Act(secondPeer,new("board-act",scored.Seq,Board:new("roll",DiceStyle:styleB)));
        var secondRoll=Last(spectator).Frame!;
        Check(secondRoll.Board!.DiceRoll is {Seat:1,Style:var secondStyle}&&secondStyle==styleB&&
            secondRoll.Board.DiceRoll.Revision>firstRoll.Board.DiceRoll!.Revision,"The next player's own appearance is used");
        secondPeer.LastAction=long.MinValue;
        sharedDiceRoom.Act(secondPeer,new("board-act",secondRoll.Seq,Board:new("roll",DiceStyle:new(999,"bad","bad"))));
        var sanitized=Last(spectator).Frame!;
        Check(sanitized.Board!.DiceRoll!.Style==new BoardDiceStyle(),"Invalid cosmetics use the safe default");
        sharedDiceRoom.Close();
        Console.WriteLine("PASS shared roller dice appearances and animation seeds across all board dice games");
        var solo=new BoardGame(BoardGameKind.FiveDice,1);
        int[] finalFaces=[];
        for(int category=0;category<BoardGame.DiceCategories.Count;category++)
        {
            Check(solo.Apply(0,new("roll"),out _),"Five Dice accepts a fresh roll");
            finalFaces=solo.View(0).Dice!;
            Check(solo.Apply(0,new("score",category),out _),"Five Dice records the category");
        }
        Check(solo.View(-1) is {Finished:true,FinalDice:{ } finalDice}&&finalDice.SequenceEqual(finalFaces),
            "The final scorecard preserves the final scored roll for spectators");

        var party=new BoardGame(BoardGameKind.Quips,10,quipTarget:3);
        var startParty=party.View(-1).Quips!;
        Check(startParty.Hand is null&&startParty.Entries.Length==0,"Quips hides hands and unsubmitted answers");
        var allHands=Enumerable.Range(0,10).Select(i=>party.View(i).Quips!.Hand!).ToArray();
        Check(allHands.All(h=>h.Length==10)&&allHands.SelectMany(h=>h).Select(c=>c.Id).Distinct().Count()==100,"Ten players receive distinct ten-card hands");
        foreach(int seat in Enumerable.Range(1,9).Reverse())
        {
            var ids=allHands[seat].Take(startParty.Prompt.Pick).Select(c=>c.Id).ToArray();
            Check(!party.Apply(seat,new("quip-submit",startParty.Round+1,Choices:ids),out _),"Reject stale round");
            Check(!party.Apply(seat,new("quip-submit",startParty.Round,Choices:allHands[0].Take(startParty.Prompt.Pick).Select(c=>c.Id).ToArray()),out _),"Reject another player's cards");
            Check(party.Apply(seat,new("quip-submit",startParty.Round,Choices:ids),out _),"Accept simultaneous responders regardless of seat order");
            Check(!party.Apply(seat,new("quip-submit",startParty.Round,Choices:ids),out _),"Reject duplicate response");
        }
        var judging=party.View(-1).Quips!;
        Check(judging.Phase==QuipPhase.Judge&&judging.Entries.Length==9&&judging.Entries.All(e=>e.Seat is null),"Nine anonymous answers");
        Check(!party.Apply(1,new("quip-judge",0),out _)&&party.Apply(0,new("quip-judge",0),out _),"Only the judge awards a point");
        var reveal=party.View(-1);
        Check(reveal.Quips is {Phase:QuipPhase.Reveal,Winner:int won}&&reveal.Totals[won]==1&&reveal.Quips.Entries.All(e=>e.Seat.HasValue),"Reveal winner and point");
        Check(party.Apply(0,new("quip-next"),out _)&&party.View(-1).Quips is {Judge:1,Round:2},"Rotate judge");
        Console.WriteLine("PASS Quips ten seats, private hands, anonymous entries, judging and rotation");
        Check(new MatchOptions(BoardGame:BoardGameKind.Dominion,BoardSeats:4).Valid&&
              !new MatchOptions(BoardGame:BoardGameKind.Dominion,BoardSeats:5).Valid,"Dominion has 2–4 players");
        foreach(int seats in new[]{2,3,4})
        {
            var dominion=new BoardGame(BoardGameKind.Dominion,seats);
            var rng=new Random(175+seats);
            var opening=dominion.View(-1).Dominion!;
            Check(opening.Pieces.Count(p=>p>=0)==(seats==2?4:0)&&opening.Remaining.All(n=>n==2),"Correct opening pieces");
            Check(!dominion.Apply(1,new("dominion-place",0),out _),"Placement respects turn order");
            int placements=0;
            while(dominion.View(-1).Dominion!.Placing)
            {
                var move=dominion.ChooseBotMove(ComputerSkill.Intermediate,rng);
                Check(dominion.Apply(dominion.ActionSeat,move,out _),"Legal opening placement");
                placements++;
            }
            var playing=dominion.View(-1).Dominion!;
            Check(placements==seats*2&&playing.Pieces.Count(p=>p>=0)==(seats==2?8:2*seats),"Snake setup completes");
            Check(playing.Breaks.All(n=>n==(seats==2?0:1)),"Wall break allowance");
            Check(!dominion.Apply(dominion.ActionSeat,new("dominion-turn",Choices:[0,48,83]),out _),"Reject illegal movement or wall");
            foreach(var action in playing.Legal)
            {
                var (a,b)=BoardGame.DominionEdge(action.Edge);
                Check(action.To==a||action.To==b,"Walls adjacent to destination");
                Check(playing.Pieces[action.From]==dominion.ActionSeat&&(action.From==action.To||playing.Pieces[action.To]<0),"Only own stones may move to vacant cells");
            }
            int turns=0;
            while(!dominion.Finished&&turns++<100)
            {
                var prior=dominion.View(-1);
                var move=dominion.ChooseBotMove((ComputerSkill)(turns%3),rng);
                Check(dominion.Apply(dominion.ActionSeat,move,out _),"CPU chooses legal combined movement/wall action");
                var after=dominion.View(-1);
                Check(after.Totals.Sum()<=49&&after.Dominion!.Territory.Count(c=>c>=0)==after.Totals.Sum(),"Territory counted once");
                int change=after.Dominion!.Walls.Count(w=>w>=0)-prior.Dominion!.Walls.Count(w=>w>=0);
                Check(change==(move.Value==1?-1:1),"Each turn changes exactly one wall");
            }
            Check(dominion.Finished,"Dominion finishes within the bounded number of wall actions");
            Check(dominion.View(-1).Winners.Length>0,"Scores determine winners");
        }
        Console.WriteLine("PASS Crystal Dominion 2–4 players, snake setup, legal movement, wall actions, scoring and CPU completion");
        var registry=new System.Collections.Concurrent.ConcurrentDictionary<string,Room>();
        var directory=new Lobby(registry,CancellationToken.None);
        var caseRequest=new LobbyRequest("Lynnaes Krasikaz @ Mateus","Board game night - The Final Final Fantasy (Clue)",
            Options:new(BoardGame:BoardGameKind.Mystery,BoardSeats:5),SupportsBoard:true,SupportsMysteryTravel:true);
        Check(directory.Create(caseRequest) is Microsoft.AspNetCore.Http.IStatusCodeHttpResult {StatusCode:200},"Five-seat Final Final Fantasy accepts a 49-character title");
        Check(directory.Create(caseRequest with {Title=new string('x',80)}) is Microsoft.AspNetCore.Http.IStatusCodeHttpResult {StatusCode:200},"Room title accepts 80 characters");
        Check(directory.Create(caseRequest with {Title=new string('x',81)}) is Microsoft.AspNetCore.Http.IStatusCodeHttpResult {StatusCode:400},"Room title has a defined maximum");
        foreach(var open in registry.Values)open.Close();
        var recover=new Room(["a","b"],"watch",CancellationToken.None,"Six-player case",new(BoardGame:BoardGameKind.Mystery,BoardSeats:6));
        var investigators=Enumerable.Range(0,6).Select(i=>recover.Claim($"Investigator {i+1}",false,owner:i==0)!).ToArray();
        var connected=investigators.Select(g=>recover.Join(g.Seat,g.GuestId,boardAware:true,mysteryAware:true)!).ToArray();
        var originalCase=Last(connected[4]).Frame!;
        var originalHand=originalCase.Board!.Mystery!.Hand!;
        Check(originalCase.Session is {WaitingForPlayers:false},"Six investigators can start");
        recover.Leave(connected[4]);
        Check(Last(connected[0]).Frame!.Guests!.Any(g=>g.Seat==4&&!g.Connected),"Fifth investigator is marked away");
        var resumedInvestigator=recover.Join(4,investigators[4].GuestId,true,boardAware:true,mysteryAware:true)!;
        Check(Last(resumedInvestigator).Frame!.Board!.Mystery!.Hand!.SequenceEqual(originalHand),"Original fifth player resumes their private evidence");
        recover.Leave(resumedInvestigator);
        var observer= recover.Claim(investigators[4].Name,true)!;
        var watcher=recover.Join(-1,observer.GuestId,boardAware:true,mysteryAware:true)!;
        var impostor=recover.Claim("Different investigator",true)!;
        var otherWatcher=recover.Join(-1,impostor.GuestId,boardAware:true,mysteryAware:true)!;
        var waiting=Last(connected[0]).Frame!;
        Check(Last(watcher).Frame!.Board!.Mystery!.Hand is null,"Spectator receives no private evidence");
        recover.Act(watcher,new("ping",0));
        Check(Last(watcher).Frame!.Board!.Mystery!.Hand is null,"Heartbeat preserves spectator privacy");
        recover.Act(connected[1],new("board-restore",waiting.Seq,TargetSeat:4,TargetGuestId:observer.GuestId));
        Check(watcher.Role<0,"A regular player cannot restore a seat");
        recover.Act(connected[0],new("board-restore",waiting.Seq,TargetSeat:4,TargetGuestId:impostor.GuestId));
        Check(otherWatcher.Role<0,"Host cannot assign a mismatched spectator");
        connected[0].LastAction=long.MinValue;
        recover.Act(connected[0],new("board-restore",waiting.Seq,TargetSeat:4,TargetGuestId:observer.GuestId));
        var restored=Last(watcher);
        Check(watcher.Role==4&&restored.CurrentSeat==4&&restored.Frame!.Board!.Mystery!.Hand!.SequenceEqual(originalHand)&&
            !restored.Frame.Session!.WaitingForPlayers,"Host restores same seat, private cards and game state");
        Check(recover.Lookup("Bearer "+investigators[4].Token) is null,"Replaced ticket is revoked");
        recover.Act(watcher,new("ping",0));
        recover.Close();
        Console.WriteLine("PASS high-seat reconnect, spectator heartbeat privacy, owner-only seat restoration and preserved evidence");
        bool placed=false;
        for(int retry=0;retry<25&&!placed;retry++)
        {
            var tiles=new BoardGame(BoardGameKind.CrosswordTiles,2);
            var rack=tiles.View(0).Rack!;
            for(int a=0;a<rack.Length&&!placed;a++)for(int b=0;b<rack.Length&&!placed;b++)
            {
                if(a==b||rack[a]=='?'||rack[b]=='?')continue;
                placed=tiles.Apply(0,new("place",Tiles:[new(84,a),new(85,b)]),out _);
                if(placed)Check(tiles.View(-1).Totals[0]==2*(BoardGame.LetterValue(rack[a])+BoardGame.LetterValue(rack[b])),"Center bonus scores once");
            }
        }
        Check(placed,"ENABLE accepts a legal opening word");
        BoardGame? blankGame=null;
        for(int retry=0;retry<160&&blankGame is null;retry++)
        {
            var candidate=new BoardGame(BoardGameKind.CrosswordTiles,2);
            string rack=candidate.View(0).Rack!;
            int blank=rack.IndexOf('?'),t=rack.IndexOf('T');
            if(blank>=0&&t>=0&&candidate.Apply(0,new("place",Tiles:[new(84,blank,'A'),new(85,t)]),out _))
                blankGame=candidate;
        }
        Check(blankGame?.View(-1) is {BlankCells:[84],Rack:null} blankView&&blankView.Grid![84]=='A'&&blankView.Totals[0]==2,
            "Committed blanks retain zero value and reveal their board position without exposing racks");

        GuildGameChecks.Run();

        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var room=new Room(["a","b"],"view",stop.Token,"Crossword",new(BoardGame:BoardGameKind.CrosswordTiles));
        var aGuest=room.Claim("A",false,owner:true)!;
        var bGuest=room.Claim("B",false)!;
        var guest=room.Claim("Watch",true)!;
        var watch=room.Join(-1,guest.GuestId,boardAware:true)!;
        var aPeer=room.Join(0,aGuest.GuestId,boardAware:true)!;
        var pre=Last(watch).Frame!;
        Check(pre.Session!.WaitingForPlayers&&pre.Board!.Rack is null,"Observer sees public board before start");
        var bPeer=room.Join(1,bGuest.GuestId,boardAware:true)!;
        var live=Last(watch).Frame!;
        Check(!live.Session!.WaitingForPlayers&&live.Board!.Rack is null&&Last(aPeer).Frame!.Board!.Rack!.Length==7,
            "Spectator never receives racks, seated player gets their rack");
        room.Act(watch,new("board-act",live.Seq,Board:new("pass")));
        Check(Last(watch).Kind=="rejected","Spectator cannot act");
        room.Leave(bPeer);
        var paused=Last(watch).Frame!;
        Check(paused.Session!.WaitingForPlayers,"Disconnect pauses the board");
        var returning=room.Join(1,bGuest.GuestId,true,boardAware:true)!;
        var resumed=Last(returning).Frame!;
        Check(!resumed.Session!.WaitingForPlayers&&resumed.Board!.Rack!.Length==7,"Reconnect restores private rack");
        room.Act(returning,new("board-act",resumed.Seq,Board:new("concede")));
        var complete=Last(watch).Frame!;
        Check(complete.Board is {Finished:true,Winners:[0],Rack:null},"Concession updates spectators and selects winner");
        int round=complete.Session!.Rack;
        watch.LastAction=long.MinValue;
        room.Act(watch,new("ready-rack",round));
        Check(Last(watch).Kind=="rejected","Spectators cannot ready");
        aPeer.LastAction=long.MinValue;
        room.Act(aPeer,new("ready-rack",round));
        Check(Last(watch).Frame is {Board.Finished:true,Session.ReadySeats:[0]},"Board waits for all seats");
        aPeer.LastAction=long.MinValue;
        room.Act(aPeer,new("unready-rack",round));
        Check(Last(watch).Frame!.Session!.ReadySeats.Length==0,"A player can cancel readiness");
        aPeer.LastAction=long.MinValue;
        room.Act(aPeer,new("ready-rack",round));
        aPeer.LastAction=long.MinValue;
        room.Act(aPeer,new("board-stand",round));
        var stood=Last(watch).Frame!;
        Check(aPeer.Role==-1&&stood.Session!.ReadySeats.Length==0&&
            !stood.Guests!.Any(p=>p.Seat==0),"Standing as host opens the seat and cancels readiness");

        watch.LastAction=long.MinValue;
        room.Act(watch,new("board-sit",round,TargetSeat:1));
        Check(Last(watch).Kind=="rejected"&&watch.Role==-1,"An occupied seat cannot be claimed");

        watch.LastAction=long.MinValue;
        room.Act(watch,new("board-sit",round,TargetSeat:0));
        var taken=Last(watch);
        Check(taken.CurrentSeat==0&&taken.Frame!.Board is
            {Finished:true,Winners:[0],CompletedPlayers:["A","B"],CompletedViewer:-1,Rack:null},
            "A spectator takes the seat without inheriting the previous player's result");

        watch.LastAction=long.MinValue;
        room.Act(watch,new("ready-rack",round));
        returning.LastAction=long.MinValue;
        room.Act(returning,new("ready-rack",round));
        var replay=Last(aPeer).Frame!;
        Check(replay.Session is {ReadySeats:[],WaitingForPlayers:false}&&replay.Session.Rack==round+1&&
            replay.Board is {Finished:false,Rack:null,Conceded:[false,false],CompletedPlayers:null}&&
            Last(watch).Frame!.Board!.Rack!.Length==7,
            "Replacement and remaining player can ready up while the previous player spectates");
        returning.LastAction=long.MinValue;
        room.Act(returning,new("board-stand",round));
        Check(Last(returning).Kind=="rejected"&&returning.Role==1,"The next live game locks seating");
        room.Close();
        await Task.CompletedTask;
        var mystery=new BoardGame(BoardGameKind.Mystery,3);
        var hands=Enumerable.Range(0,3).Select(i=>mystery.View(i).Mystery!.Hand!).ToArray();
        Check(hands.All(hand=>hand.Length==6)&&hands.SelectMany(hand=>hand).Distinct().Count()==18,"Mystery deals unique evidence");
        Check(mystery.View(-1).Mystery is {Hand:null,Disclosures:null,Solution:null},"Mystery spectators see no secret evidence");
        Check(CaseBoard.Doors.Count(door=>door.Room==7)==4&&CaseBoard.Reachable(6,4)[7]==4&&
            CaseBoard.Reachable(7,4)[8]==4&&!CaseBoard.Reachable(6,3).ContainsKey(7),"South destinations take four moves");
        for(int a=0;a<CaseBoard.RoomCount;a++)
        for(int b=a+1;b<CaseBoard.RoomCount;b++)
            Check(CaseBoard.Reachable(a,400)[b]==CaseBoard.Reachable(b,400)[a],"Road distances are symmetric");
        var traveler=new BoardGame(BoardGameKind.Mystery,3);
        Check(traveler.Apply(0,new("roll"),out _),"Investigator rolls");
        var rolled=traveler.View(0).Mystery!;
        int road=rolled.Destinations.First(node=>!CaseBoard.IsRoom(node));
        Check(rolled.Roll is >=1 and <=6&&!traveler.Apply(0,new("move",9999),out _)&&
            traveler.Apply(0,new("move",road),out _)&&traveler.Turn==1&&traveler.View(-1).Mystery!.Locations[0]==road,
            "Travel validates destinations and preserves a token when its turn ends on a road");
        Check(CaseBoard.Shortcut(0)==8&&CaseBoard.Shortcut(8)==0&&CaseBoard.Shortcut(2)==6&&CaseBoard.Shortcut(6)==2&&
            mystery.Apply(0,new("shortcut",8),out _),"Opposite-corner ferries work before rolling");
        const int destination=8;
        var held=hands[1].Concat(hands[2]).First(card=>card.Category<2);
        var inquiry=new CaseTheory(held.Category==0?held.Index:0,held.Category==1?held.Index:0,destination);
        Check(mystery.Apply(0,new("inquire",Theory:inquiry),out _)&&mystery.AwaitingCaseResponse,"Matching evidence starts a refutation");
        int responder=mystery.ActionSeat;
        var options=mystery.View(responder).Mystery!.ReplyOptions!;
        Check(options.Length>0&&mystery.View(0).Mystery!.ReplyOptions is null&&mystery.View(-1).Mystery!.ReplyOptions is null,
            "Only the respondent sees eligible evidence");
        Check(mystery.AutoRefuteCase()&&mystery.View(0).Mystery!.Disclosures is [{Seat:var source,Card:var shown}]&&
            source==responder&&options.Contains(shown)&&mystery.View(-1).Mystery!.Disclosures is null&&
            mystery.View(responder).Mystery!.Disclosures is [],"Only investigator receives the private refutation");
        var dealt=hands.SelectMany(hand=>hand).ToHashSet();
        int Missing(int category,int size)=>Enumerable.Range(0,size).Single(i=>!dealt.Contains(new(category,i)));
        var solution=new CaseTheory(Missing(0,6),Missing(1,6),Missing(2,9));
        var wrong=solution with {Suspect=(solution.Suspect+1)%6};
        int accuser=mystery.ActionSeat;
        Check(mystery.Apply(accuser,new("accuse",Theory:wrong),out _)&&
            mystery.View(-1).Mystery is {Solution:null} unresolved&&unresolved.Eliminated[accuser],"A wrong accusation keeps the solution private");
        int winner=mystery.ActionSeat;
        Check(mystery.Apply(winner,new("accuse",Theory:solution),out _)&&mystery.View(-1).Winners.SequenceEqual([winner])&&
            mystery.View(-1).Mystery!.Solution==solution,"A correct accusation reveals the solution and winner");
        Console.WriteLine("PASS Midnight Case movement, private evidence, accusations and scoring");
        foreach(var kind in Enum.GetValues<BoardGameKind>().Where(k=>!BoardGame.IsNewClassic(k)))
        {
            var game=new BoardGame(kind,BoardGame.MinimumBoardSeats(kind));
            var rng=new Random(411);
            int steps=0;
            while(!game.Finished&&steps++<(BoardGame.TrickGame(kind)?10000:1000))
            {
                var move=game.ChooseBotMove((ComputerSkill)(steps%3),rng);
                var prior=kind==BoardGameKind.ColorMatch&&move.Kind=="play"?game.View(-1).ColorMatch:null;
                Check(game.Apply(game.ActionSeat,move,out var error),$"{kind} CPU selects a legal move: {error}");
                if(prior is {Deck:>4})
                    Check(game.View(-1).ColorMatch is {Hand:null,Previous:{ } previous}&&previous==prior.Top,
                        "A played card exposes the prior discard to spectators without exposing hands");
            }
            Check(game.Finished,$"{kind} CPUs finish a game");
        }
        bool burstPlayed=false;
        for(int retry=0;retry<160&&!burstPlayed;retry++)
        {
            var gems=new BoardGame(BoardGameKind.ColorMatch,3);
            var start=gems.View(0);
            var hand=start.ColorMatch!.Hand!;
            var burst=hand.FirstOrDefault(card=>card.Kind==ColorCardKind.Burst);
            if(burst is null||!hand.Any(card=>card.Color==start.ColorMatch.Color))continue;
            Check(!gems.Apply(1,new("play",burst.Id,Color:2),out _)&&gems.View(0).ActionRevision==start.ActionRevision,
                "An out-of-turn play leaves inactivity tracking unchanged");
            Check(start.ColorMatch.Playable!.Contains(burst.Id)&&gems.Apply(0,new("play",burst.Id,Color:2),out _),
                "Burst remains playable while holding the active color");
            var result=gems.View(-1);
            Check(result.ColorMatch is {Color:2,HandCounts:[6,11,7]}&&result.Turn==2&&
                result.ActionRevision==start.ActionRevision+1,"Burst changes color, skips the target after four cards, and records activity");
            burstPlayed=true;
        }
        Check(burstPlayed,"Gems checks its unrestricted Burst rule");
        bool drewWithBurst=false;
        for(int retry=0;retry<160&&!drewWithBurst;retry++)
        {
            var gems=new BoardGame(BoardGameKind.ColorMatch,3);
            var burst=gems.View(0).ColorMatch!.Hand!.FirstOrDefault(card=>card.Kind==ColorCardKind.Burst);
            if(burst is null)continue;
            Check(gems.Apply(0,new("draw"),out _)&&gems.Turn==0&&gems.View(0).ColorMatch!.DrawnCard is not null,
                "Drawing with Burst in hand leaves the option to play or pass");
            Check(gems.View(0).ColorMatch!.Playable!.Contains(burst.Id)&&gems.Apply(0,new("play",burst.Id,Color:1),out _),
                "A held Burst is available after drawing");
            drewWithBurst=true;
        }
        Check(drewWithBurst,"Gems checks Burst after drawing");

        var colorRoom=new Room(["a","b"],"view",CancellationToken.None,"Color Match",new(BoardGame:BoardGameKind.ColorMatch));
        var ca=colorRoom.Claim("A",false,owner:true)!;
        var cb=colorRoom.Claim("B",false)!;
        var cw=colorRoom.Claim("Observer",true)!;
        Check(colorRoom.Join(0,ca.GuestId,boardAware:true) is null,"Older board clients cannot open a Color Match room");
        var cp=colorRoom.Join(0,ca.GuestId,boardAware:true,colorMatchAware:true)!;
        colorRoom.Join(1,cb.GuestId,boardAware:true,colorMatchAware:true);
        var co=colorRoom.Join(-1,cw.GuestId,boardAware:true,colorMatchAware:true)!;
        Check(Last(co).Frame!.Board!.ColorMatch is {Hand:null,Playable:null,HandCounts:[7,7]}&&
            Last(cp).Frame!.Board!.ColorMatch!.Hand!.Length==7,"Color Match keeps hands private");
        colorRoom.Close();
        Console.WriteLine("PASS Color Match privacy and all three CPU difficulties across board games");
        Console.WriteLine("PASS board seat limits, dice scoring and holds, ENABLE word scoring, spectator privacy, reconnect and concede");
    }
}




