using Poolshark.Core;

static class AirshipTriviaChecks
{
    private static void Require(bool condition,string message){if(!condition)throw new Exception(message);}
    private sealed class AnswerRandom(bool correct):Random(42) { public override double NextDouble()=>correct?0:0.99; }
    private static void CheckTrialSeals()
    {
        var game=new BoardGame(BoardGameKind.BrightTrial,2);
        bool ordinary=false,crossroads=false,duplicate=false,incorrect=false;
        for(int step=0;step<100&&!game.Finished&&!(ordinary&&crossroads&&duplicate&&incorrect);step++)
        {
            int seat=game.Turn;
            Require(game.Apply(seat,new("trial-roll"),out _),"Roll for seal test");
            var before=game.View(seat).BrightTrial!;
            int oldMask=before.Seals[seat];
            Require(before.LastAnswer==game.View(-1).BrightTrial!.LastAnswer,"Persistent public result");
            int target=before.Destinations.FirstOrDefault(i=>BoardGame.TrialSpaces[i].Category>=0&&!BoardGame.TrialSpaces[i].Seal,-1);
            if(ordinary)
            {
                int intersection=before.Destinations.FirstOrDefault(i=>BoardGame.TrialSpaces[i].Category==-1,-1);
                if(intersection>=0)target=intersection;
            }
            if(target<0)target=before.Destinations.First(i=>i!=BoardGame.TrialCenter);
            Require(game.Apply(seat,new("trial-move",target),out _),"Move to question");
            bool cross=BoardGame.TrialSpaces[target].Category==-1;
            if(cross)
            {
                int category=Enumerable.Range(0,6).FirstOrDefault(c=>!crossroads?(oldMask&(1<<c))==0:(oldMask&(1<<c))!=0,-1);
                if(category<0)category=0;
                Require(game.Apply(seat,new("trial-category",category),out _),"Choose crossroads category");
            }
            int asked=game.View(seat).BrightTrial!.Category;
            bool correct=ordinary&&seat==1&&!incorrect?false:true;
            var answer=game.ChooseBotMove(ComputerSkill.Advanced,new AnswerRandom(correct));
            Require(game.Apply(seat,answer,out _),"Answer accepted");
            int expected=correct?oldMask|(1<<asked):oldMask;
            var result=game.View(-1);
            Require(result.BrightTrial!.Seals[seat]==expected&&result.Totals[seat]==System.Numerics.BitOperations.PopCount((uint)expected),"Correct category earns exactly one seal");
            Require(result.BrightTrial.LastAnswer is {} last&&last.Correct==correct&&last.SealAwarded==(expected!=oldMask)&&last.Category==asked&&last.SealCount==result.Totals[seat],"Public answer award feedback");
            if(correct&&expected!=oldMask&&!cross&&!BoardGame.TrialSpaces[target].Seal)ordinary=true;
            if(correct&&expected!=oldMask&&cross)crossroads=true;
            if(correct&&expected==oldMask)duplicate=true;
            if(!correct)incorrect=true;
        }
        Require(ordinary&&crossroads&&duplicate&&incorrect,"All seal award scenarios exercised");
        Console.WriteLine("PASS ordinary and crossroads seal awards, duplicate and wrong answers, public feedback");
    }

    private static void CheckTrialQuestionLibrary()
    {
        var counts=BoardGame.TrialQuestionCounts;
        Require(counts.Length==6&&counts.All(c=>c>=200)&&counts.Sum()==3249,"Expanded six-category question library");
        var deck=new BoardGame.TrialQuestionDeck();
        int reserved=deck.Draw(1);
        var science=new HashSet<int>();
        for(int i=0;i<counts[0];i++)Require(science.Add(deck.Draw(0)),"Science cards do not repeat before exhaustion");
        Require(science.Contains(deck.Draw(0)),"Only exhausted category recycles");
        for(int i=1;i<counts[1];i++)Require(deck.Draw(1)!=reserved,"Other category history survives science refill");
        Require(new HashSet<int>(Enumerable.Range(0,50).Select(_=>deck.Draw(4))).Count==50,"Words has substantial variety");
        var shared=new BoardGame.TrialQuestionDeck();
        var encountered=new HashSet<string>();
        var answerSlots=new HashSet<int>();
        for(int gameIndex=0;gameIndex<5;gameIndex++)
        {
            var game=new BoardGame(BoardGameKind.BrightTrial,2,trialDeck:shared);

            for(int actions=0;actions<35&&!game.Finished;actions++)
            {
                var view=game.View(-1).BrightTrial!;
                var move=game.ChooseBotMove(ComputerSkill.Advanced,new AnswerRandom(true));
                if(view.Phase=="answer")
                {
                    Require(encountered.Add(view.Question!.Text),"No repeated questions across shared-deck rematches");
                    Require(view.Question.Answers.Length is 3 or 4&&view.Question.Answers.Distinct().Count()==view.Question.Answers.Length,"Valid unique answer options");
                    answerSlots.Add(move.Value);
                    string answer=view.Question.Answers[move.Value];
                    Require(game.Apply(game.Turn,move,out _),"Correct shuffled answer accepted");
                    Require(game.View(-1).BrightTrial!.LastAnswer is {Correct:true} last&&last.Answer==answer,"Correct answer survives shuffle");
                }
                else Require(game.Apply(game.Turn,move,out _),"Legal trial action");
            }
        }
        Require(encountered.Count>30&&answerSlots.Count>=3,"Multiple games and shuffled answer positions");
        Console.WriteLine($"PASS {counts.Sum()} Bright Trial questions, independent category refills, rematch history and shuffled answers.");
    }
    private static void CheckTrialAnswerTimer()
    {
        var game=new BoardGame(BoardGameKind.BrightTrial,2);
        Require(game.Apply(0,new("trial-roll"),out _),"Roll before timed question");
        Require(game.View(-1).BrightTrial!.AnswerMs is null,"No timer during movement");
        var destination=game.View(-1).BrightTrial!.Destinations.First();
        Require(game.Apply(0,new("trial-move",destination),out _),"Reach a question");
        if(game.View(-1).BrightTrial!.Phase=="category")
        {
            Require(game.View(-1).BrightTrial!.AnswerMs is null,"No timer during category selection");
            Require(game.Apply(0,new("trial-category",0),out _),"Choose category before the clock");
        }
        var first=game.View(-1).BrightTrial!;
        Require(first.AnswerMs is >19000 and <=20000&&first.Question is not null,"20-second timer starts with question");
        long now=Environment.TickCount64;
        Require(!game.TickTrialTimer(now+7000,true),"Disconnect pauses the remaining answer time");
        var paused=game.View(-1).BrightTrial!.AnswerMs;
        Require(paused is >12000 and <=13000,"Pause preserves elapsed time");
        Require(!game.TickTrialTimer(now+120000,true)&&game.View(-1).BrightTrial!.AnswerMs==paused,"Long disconnection does not consume answer time");
        Require(!game.TickTrialTimer(now+120000,false),"Reconnect resumes remaining time");
        Require(game.TickTrialTimer(now+135000,false),"Time expires after the remaining interval");
        var expired=game.View(-1);
        Require(expired.Turn==1&&expired.Totals[0]==0&&expired.BrightTrial is {Phase:"roll",AnswerMs:null,LastAnswer:{TimedOut:true,Correct:false,SealAwarded:false}},
            "Timeout reveals the correct answer and advances without awarding a seal");
        Require(first.Question!.Answers.Contains(expired.BrightTrial!.LastAnswer!.Answer),"Timeout shows the authoritative answer");
        Require(!game.Apply(0,new("trial-answer",0),out _),"Late answers are rejected");
        Console.WriteLine("PASS Bright Trial 20-second answer timer, disconnect pause, expiry and late-answer rejection.");
    }
    public static void Run()
    {
        Require(!new MatchOptions(BoardGame:BoardGameKind.Skyline,BoardSeats:6).Valid&&new MatchOptions(BoardGame:BoardGameKind.BrightTrial,BoardSeats:6).Valid,"Seat limits");
        Require(BoardGame.SkyPorts.Length==42&&BoardGame.SkyRoutes.Length==123,"Skyport route count");
        Require(BoardGame.SkyRoutes.GroupBy(r=>(r.A,r.B)).Count(g=>g.Count()==2)==22,"Parallel airways");
        Require(BoardGame.SkyRoutes.Select(r=>r.Length).Distinct().Count()==6,"Route lengths");
        Require(BoardGame.TrialSpaces.Length==61&&BoardGame.TrialSpaces.Count(s=>s.Seal)==6,"Trial layout");
        Require(BoardGame.TrialSpaces[BoardGame.TrialCenter].Links.Length==4,"Four center approaches");
        CheckTrialAnswerTimer();
        CheckTrialQuestionLibrary();
        CheckTrialSeals();
        foreach(var kind in new[]{BoardGameKind.Skyline,BoardGameKind.BrightTrial})
        {
            var game=new BoardGame(kind,3);var random=new Random(9283);
            Require(!game.Apply(1,new(kind==BoardGameKind.Skyline?"sky-draw":"trial-roll"),out _),"Out-of-turn action");
            if(kind==BoardGameKind.Skyline)
            {
                Require(game.View(-1).Skyline is {Hand:null,Contracts:null},"Spectator sees private cards");
                Require(game.View(0).Skyline is {Hand:not null,Contracts:{Length:3}},"Player sees own cards");
                Require(!game.Apply(0,new("sky-claim",999,Color:0),out _),"Invalid route");
            }
            else
            {
                Require(!game.Apply(0,new("trial-move",BoardGame.TrialCenter),out _),"Premature center entry");
                Require(game.Apply(0,new("trial-roll"),out _),"Movement roll accepted");
                var rolled=game.View(0);var watched=game.View(-1);
                Require(rolled.BrightTrial is {Die:>=1 and <=6,Phase:"move"}&&rolled.BrightTrial.Destinations.Length>0,"Valid die and reachable spaces");
                Require(watched.BrightTrial!.Die==rolled.BrightTrial!.Die&&watched.ActionRevision==rolled.ActionRevision&&watched.BrightTrial.Destinations.SequenceEqual(rolled.BrightTrial.Destinations),"All viewers receive the same accepted roll and revision");
                Require(!game.Apply(0,new("trial-roll"),out _),"Second roll rejected");
                Require(game.View(0).ActionRevision==rolled.ActionRevision,"Rejected rolls do not restart the animation");
            }
            int actions=0;
            while(!game.Finished&&actions++<5000)
            {
                int actor=game.ActionSeat;
                var move=game.ChooseBotMove(ComputerSkill.Advanced,random);
                Require(game.Apply(actor,move,out var error),$"{kind} bot action {move.Kind}: {error}");
                if(kind==BoardGameKind.Skyline)Require(game.View(-1).Skyline is {Hand:null,Contracts:null},"Spectator private data");
            }
            Require(game.Finished&&game.View(-1).Winners.Length>0,$"{kind} game did not finish");
            Console.WriteLine($"{kind}: completed {actions} actions, winners {string.Join(",",game.View(-1).Winners)}");
        }
        foreach(var kind in new[]{BoardGameKind.Skyline,BoardGameKind.BrightTrial})
        {
            using var stop=new CancellationTokenSource();
            var room=new Room(["a","b"],"view",stop.Token,"New board",new(BoardGame:kind));
            var host=room.Claim("Host",false,owner:true)!;
            var opponent=room.Claim("Guest",false)!;
            var watcher=room.Claim("Watch",true)!;
            Require(room.Join(0,host.GuestId,boardAware:true)==null,"Old client should be rejected");
            var a=room.Join(0,host.GuestId,boardAware:true,skylineTrialAware:true)!;
            var b=room.Join(1,opponent.GuestId,boardAware:true,skylineTrialAware:true)!;
            var w=room.Join(-1,watcher.GuestId,boardAware:true,skylineTrialAware:true)!;
            RelayNotice Last(Peer p){RelayNotice? last=null;while(p.Out.Reader.TryRead(out var x))last=x;return last!;}
            var live=Last(a).Frame!;
            var watched=Last(w).Frame!;
            Require(!live.Session!.WaitingForPlayers&&watched.Board!.Kind==kind,"Room and spectator frame");
            if(kind==BoardGameKind.Skyline)Require(watched.Board!.Skyline is {Hand:null,Contracts:null}&&live.Board!.Skyline is {Hand:not null},"Relay private views");
            room.Act(a,new("board-act",live.Seq,Board:new(kind==BoardGameKind.Skyline?"sky-draw":"trial-roll",-1)));
            var changed=Last(w).Frame!;
            Require(changed.Board!.ActionRevision>live.Board!.ActionRevision,"Relay broadcasts action");
            room.Leave(b);
            Require(Last(w).Frame!.Session!.WaitingForPlayers,"Disconnect pauses");
            var resumed=room.Join(1,opponent.GuestId,true,boardAware:true,skylineTrialAware:true)!;
            var back=Last(resumed).Frame!;
            Require(!back.Session!.WaitingForPlayers,"Reconnect resumes");
            room.Act(resumed,new("board-act",back.Seq,Board:new("concede")));
            Require(Last(w).Frame!.Board!.Finished,"Concession reaches watcher");
            room.Close();
        }
        Console.WriteLine("Skyline and Bright Trial checks passed.");
    }
}




