namespace Poolshark.Core;

public sealed record SkyPort(string Name,float X,float Y);
public sealed record SkyRoute(int A,int B,int Length,int Color,int Offset);
public sealed record SkyContract(int A,int B,int Points);
public sealed record SkylineView(int[] Owners,int[] Fleets,int[] HandCounts,int[] ContractCounts,int[]? Hand,int[] Market,SkyContract[]? Contracts,bool[]? Connected,int Deck,int ContractDeck,int FinalTurns,int Draws);
public sealed record TrialSpace(float X,float Y,int Category,bool Seal,int[] Links);
public sealed record TrialQuestion(string Text,string[] Answers);
public sealed record TrialAnswerResult(int Seat,int Category,bool Correct,bool SealAwarded,string Answer,int SealCount,bool TimedOut=false);
public sealed record BrightTrialView(int[] Positions,int[] Seals,int Die,int[] Destinations,string Phase,TrialQuestion? Question,int Category,TrialAnswerResult? LastAnswer=null,int LibrarySize=0,int? AnswerMs=null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public long ReceivedAt {get;init;}
}
public sealed partial class BoardGame
{
    public const string SkylineTitle="Skyline Express", BrightTrialTitle="The Bright Trial";
    public static int MinimumBoardSeats(BoardGameKind game)=>TrickGame(game)?4:game is BoardGameKind.Mystery or BoardGameKind.Phantom or BoardGameKind.Quips?3:2;
    public static int MaximumBoardSeats(BoardGameKind game)=>game switch {BoardGameKind.Hearts or BoardGameKind.Spades or BoardGameKind.Euchre or BoardGameKind.War=>4,BoardGameKind.Blackjack=>7,BoardGameKind.Quips=>10,BoardGameKind.Guild=>8,BoardGameKind.CrosswordTiles or BoardGameKind.Dominion=>4,BoardGameKind.Skyline=>5,BoardGameKind.Airship or BoardGameKind.Crowns or BoardGameKind.CrystalKings or BoardGameKind.AetherFour=>2,_=>6};
    public static readonly string[] FleetColors=["Ruby","Amber","Jade","Sapphire","Violet","Pearl","Copper","Obsidian","Wild","Neutral"];
    public static readonly SkyPort[] SkyPorts=CreatePorts();
    public static readonly SkyRoute[] SkyRoutes=CreateRoutes();
    private static SkyPort[] CreatePorts()
    {
        string[] names=["Old Sharlayan","Labyrinthos","Idyllshire","Ishgard","Ala Mhigo","Garlemald","Radz-at-Han",
            "Coerthas","Tailfeather","Falcon's Nest","Camp Dragonhead","Rhalgr's Reach","Bokairo Inn","Kugane",
            "Aleport","Wineport","Revenant's Toll","Gridania","Castrum Oriens","Doma","Namai",
            "Limsa Lominsa","Costa del Sol","Vesper Bay","Hawthorne Hut","Azim Steppe","Kienkan","Isari",
            "Moraby Bay","Summerford","Ul'dah","Drybone","The Peaks","Yedlihmad","Tamamizu",
            "Mist","Cedarwood","Little Ala Mhigo","Gold Saucer","The Fringes","Palaka's Stand","The Ruby Sea"];
        (int X,int Y)[] jitter=[(0,0),(7,-17),(-5,12),(9,-8),(-4,8),(6,-12),(-3,0)];
        return names.Select((name,i)=>{int r=i/7,c=i%7;var j=jitter[(r*3+c)%7];return new SkyPort(name,(93+c*164+(r%2==1?15:-10)+j.X)/1180f,(86+r*122+j.Y)/790f);}).ToArray();
    }
    private static SkyRoute[] CreateRoutes()
    {
        var routes=new List<SkyRoute>();
        void Add(int a,int b,int offset=0)
        {
            int n=routes.Count,len=1+(a*7+b*11+n*5+n/7)%6,color=(a*3+b*5+n+n/9)%9;
            routes.Add(new(a,b,len,color==8?9:color,offset));
        }
        for(int r=0;r<6;r++)for(int c=0;c<7;c++)
        {
            int a=r*7+c;
            if(c<6)Add(a,a+1);
            if(r<5){Add(a,a+7);if(c<6)Add(a,a+8);}
        }
        int count=routes.Count;
        for(int k=0;k<22;k++){int i=(int)((k+.5)*count/22);var route=routes[i];routes[i]=route with {Offset=-1};Add(route.A,route.B,1);}
        return routes.ToArray();
    }
    private int[] skyOwners=[],skyFleets=[],skyMarket=[];
    private int[][] skyHands=[];
    private List<SkyContract>[] skyContracts=[];
    private readonly List<int> skyDeck=[],skyDiscard=[];
    private readonly List<SkyContract> skyContractDeck=[];
    private int skyFinalTurns=-1,skyDraws,skyPasses;
    private void InitializeSkyline()
    {
        skyOwners=Enumerable.Repeat(-1,SkyRoutes.Length).ToArray();
        skyFleets=Enumerable.Repeat(45,seats).ToArray();
        skyHands=Enumerable.Range(0,seats).Select(_=>new int[9]).ToArray();
        skyContracts=Enumerable.Range(0,seats).Select(_=>new List<SkyContract>()).ToArray();
        for(int color=0;color<9;color++)skyDeck.AddRange(Enumerable.Repeat(color,color==8?14:12));
        for(int a=0;a<SkyPorts.Length;a++)
        {
            int b=(a*13+17)%42,d=Math.Abs(a/7-b/7)+Math.Abs(a%7-b%7);
            if(d>=3&&!skyContractDeck.Any(c=>c.A==b&&c.B==a))skyContractDeck.Add(new(a,b,6+d*2));
        }
        // Add extra distinct interregional voyages.
        for(int a=0;skyContractDeck.Count<38&&a<42;a++)
        {
            int b=(a+20)%42;
            if(!skyContractDeck.Any(c=>c.A==a&&c.B==b||c.A==b&&c.B==a))skyContractDeck.Add(new(a,b,18));
        }
        for(int s=0;s<seats;s++)
        {
            for(int i=0;i<4;i++)skyHands[s][SkyDraw()]++;
            for(int i=0;i<3;i++)skyContracts[s].Add(SkyContractDraw());
        }
        skyMarket=Enumerable.Range(0,5).Select(_=>SkyDraw()).ToArray();
    }
    private int SkyDraw()
    {
        if(skyDeck.Count==0){skyDeck.AddRange(skyDiscard);skyDiscard.Clear();}
        if(skyDeck.Count==0)return -1;
        int i=System.Security.Cryptography.RandomNumberGenerator.GetInt32(skyDeck.Count),c=skyDeck[i];skyDeck.RemoveAt(i);return c;
    }
    private SkyContract SkyContractDraw(){int i=System.Security.Cryptography.RandomNumberGenerator.GetInt32(skyContractDeck.Count);var c=skyContractDeck[i];skyContractDeck.RemoveAt(i);return c;}
    private bool SkyConnected(int seat,int a,int b)
    {
        var seen=new HashSet<int>{a};var queue=new Queue<int>();queue.Enqueue(a);
        while(queue.TryDequeue(out int p))
        {
            if(p==b)return true;
            for(int i=0;i<SkyRoutes.Length;i++)
            {
                if(skyOwners[i]!=seat)continue;
                var r=SkyRoutes[i];int next=r.A==p?r.B:r.B==p?r.A:-1;
                if(next>=0&&seen.Add(next))queue.Enqueue(next);
            }
        }
        return false;
    }
    private SkylineView SkylineSnapshot(int viewer)=>new([..skyOwners],[..skyFleets],skyHands.Select(h=>h.Sum()).ToArray(),skyContracts.Select(c=>c.Count).ToArray(),
        Active(viewer)?[..skyHands[viewer]]:null,[..skyMarket],Active(viewer)?[..skyContracts[viewer]]:null,Active(viewer)?skyContracts[viewer].Select(c=>SkyConnected(viewer,c.A,c.B)).ToArray():null,skyDeck.Count+skyDiscard.Count,skyContractDeck.Count,skyFinalTurns,skyDraws);
    private bool SkyCanClaim(int seat,int id,int color)
    {
        if(id<0||id>=SkyRoutes.Length||color<0||color>7||skyOwners[id]>=0)return false;
        var r=SkyRoutes[id];
        if(r.Color!=9&&r.Color!=color||skyFleets[seat]<r.Length||skyHands[seat][color]+skyHands[seat][8]<r.Length)return false;
        return !Enumerable.Range(0,SkyRoutes.Length).Any(i=>SkyRoutes[i].A==r.A&&SkyRoutes[i].B==r.B&&skyOwners[i]>=0&&(seats<=3||skyOwners[i]==seat));
    }
    private void SkyFinish()
    {
        if(finished)return;
        for(int s=0;s<seats;s++)foreach(var contract in skyContracts[s])scores[s]+=SkyConnected(s,contract.A,contract.B)?contract.Points:-contract.Points;
        finished=true;message="Voyage scores finalized.";
    }
    private void SkyEndTurn(bool passed=false)
    {
        skyDraws=0;skyPasses=passed?skyPasses+1:0;
        if(skyFinalTurns>=0){if(--skyFinalTurns<=0){SkyFinish();return;}}
        else if(skyFleets[turn]<=2)skyFinalTurns=conceded.Count(c=>!c);
        if(skyPasses>=conceded.Count(c=>!c)*2){SkyFinish();return;}
        AdvanceTurn();
    }
    private bool ApplySkyline(int seat,BoardMove move,out string error)
    {
        error="Choose an available flight action.";
        if(finished||!Active(seat))return false;
        if(move.Kind=="concede"){conceded[seat]=true;message=$"Seat {seat+1} conceded.";if(conceded.Count(c=>!c)<=1){SkyFinish();return true;}if(turn==seat)SkyEndTurn();return true;}
        if(seat!=turn){error="Wait for your turn.";return false;}
        switch(move.Kind)
        {
            case "sky-draw":
                if(move.Value is < -1 or > 4)return false;
                if(move.Value>=0&&(skyMarket[move.Value]<0||skyDraws>0&&skyMarket[move.Value]==8))return false;
                int card=move.Value<0?SkyDraw():skyMarket[move.Value];
                if(card<0)return false;
                if(move.Value>=0)skyMarket[move.Value]=SkyDraw();
                skyHands[seat][card]++;skyDraws++;
                message=$"Seat {seat+1} drew a fleet card.";
                if(skyDraws==2||move.Value>=0&&card==8)SkyEndTurn();
                return true;
            case "sky-claim":
                if(skyDraws>0||!SkyCanClaim(seat,move.Value,move.Color)){error="That airway cannot be claimed with those cards.";return false;}
                var r=SkyRoutes[move.Value];int normal=Math.Min(skyHands[seat][move.Color],r.Length);
                skyHands[seat][move.Color]-=normal;skyHands[seat][8]-=r.Length-normal;
                skyDiscard.AddRange(Enumerable.Repeat(move.Color,normal));skyDiscard.AddRange(Enumerable.Repeat(8,r.Length-normal));
                skyOwners[move.Value]=seat;skyFleets[seat]-=r.Length;scores[seat]+=new[]{0,1,3,5,8,12,17}[r.Length];
                message=$"Seat {seat+1} claimed {SkyPorts[r.A].Name} → {SkyPorts[r.B].Name}.";
                SkyEndTurn();return true;
            case "sky-contract":
                if(skyDraws>0||skyContractDeck.Count==0)return false;
                skyContracts[seat].Add(SkyContractDraw());message=$"Seat {seat+1} took a voyage contract.";SkyEndTurn();return true;
            case "sky-pass":message=$"Seat {seat+1} ended the turn.";SkyEndTurn(skyDraws==0);return true;
            default:return false;
        }
    }
    private BoardMove ChooseSkylineMove(ComputerSkill skill,Random random)
    {
        if(skyDraws==0)
        {
            var claims=(from id in Enumerable.Range(0,SkyRoutes.Length) from color in Enumerable.Range(0,8) where SkyCanClaim(turn,id,color) select new BoardMove("sky-claim",id,Color:color)).ToArray();
            if(claims.Length>0)
            {
                if(skill==ComputerSkill.Beginner)return claims[random.Next(claims.Length)];
                return claims.MaxBy(m=>SkyRoutes[m.Value].Length+(skill==ComputerSkill.Advanced?skyContracts[turn].Count(c=>c.A==SkyRoutes[m.Value].A||c.B==SkyRoutes[m.Value].B||c.B==SkyRoutes[m.Value].A||c.A==SkyRoutes[m.Value].B)*3:0))!;
            }
        }
        var legal=Enumerable.Range(0,5).Where(i=>skyMarket[i]>=0&&(skyDraws==0||skyMarket[i]!=8)).ToArray();
        if(legal.Length>0)return new("sky-draw",skill==ComputerSkill.Beginner?legal[random.Next(legal.Length)]:legal.MaxBy(i=>skyMarket[i]==8?20:skyHands[turn][skyMarket[i]]));
        return new(skyDeck.Count+skyDiscard.Count>0?"sky-draw":"sky-pass",-1);
    }

    public static readonly string[] TrialCategories=["Science","Geography","Arts","History","Words","Play"];
    public static readonly TrialSpace[] TrialSpaces=CreateTrialSpaces();
    public const int TrialCenter=56;
    private static TrialSpace[] CreateTrialSpaces()
    {
        var positions=new List<(float X,float Y,int Category,bool Seal)>();
        var links=new List<List<int>>();
        void Node(double angle,double radius,int category,bool seal=false){positions.Add(((float)(.5+radius*Math.Cos(angle)),(float)(.5+radius*Math.Sin(angle)),category,seal));links.Add([]);}
        void Link(int a,int b){links[a].Add(b);links[b].Add(a);}
        int[] seals=[0,5,10,16,21,26];
        for(int i=0;i<32;i++){int index=Array.IndexOf(seals,i);Node(i*Math.Tau/32-Math.PI/2,.43,index>=0?index:i%6,index>=0);}
        for(int i=0;i<16;i++)Node(i*Math.Tau/16-Math.PI/2,.27,(i+2)%6);
        for(int i=0;i<32;i++)Link(i,(i+1)%32);
        for(int i=0;i<16;i++)Link(32+i,32+(i+1)%16);
        for(int j=0;j<8;j++){Node(j*Math.PI/4-Math.PI/2,.35,-1);Link(j*4,48+j);Link(48+j,32+j*2);}
        Node(0,0,-2);
        for(int j=0;j<4;j++){Node(j*Math.PI/2-Math.PI/2,.15,-1);Link(32+j*4,57+j);Link(57+j,TrialCenter);}
        return positions.Select((p,i)=>new TrialSpace(p.X,p.Y,p.Category,p.Seal,[..links[i]])).ToArray();
    }
    private int[] trialPositions=[],trialSeals=[];
    private int trialDie,trialCategory,trialQuestion=-1;
    private string trialPhase="roll";
    private TrialAnswerResult? trialLastAnswer;
    private TrialQuestionDeck? trialDeck;
    private string[] trialAnswers=[];
    private int trialCorrect;
    public const int TrialAnswerSeconds=20;
    private long trialClockAt;
    private int trialAnswerRemaining;
    private bool trialClockPaused;

    private int TrialRemaining(long now)=>Math.Max(0,trialAnswerRemaining-
        (trialClockPaused?0:(int)Math.Clamp(now-trialClockAt,0,int.MaxValue)));

    public bool TickTrialTimer(bool paused=false)=>TickTrialTimer(Environment.TickCount64,paused);

    internal bool TickTrialTimer(long now,bool paused)
    {
        if(kind!=BoardGameKind.BrightTrial||finished||trialPhase!="answer")return false;
        trialAnswerRemaining=TrialRemaining(now);
        trialClockAt=now;
        trialClockPaused=paused;
        if(trialAnswerRemaining>0||paused)return false;
        ResolveTrialAnswer(false,true);
        actionRevision++;
        return true;
    }
    private void InitializeBrightTrial(TrialQuestionDeck? history){trialDeck=history??new();trialPositions=Enumerable.Range(0,seats).Select(i=>i*32/seats).ToArray();trialSeals=new int[seats];}
    private int[] TrialDestinations()
    {
        var result=new HashSet<int>();var visited=new HashSet<int>{trialPositions[turn]};
        void Walk(int p,int remaining)
        {
            if(remaining==0){result.Add(p);return;}
            foreach(int n in TrialSpaces[p].Links)
            {
                if(n==TrialCenter&&(trialSeals[turn]!=63||remaining!=1)||!visited.Add(n))continue;
                Walk(n,remaining-1);visited.Remove(n);
            }
        }
        Walk(trialPositions[turn],trialDie);return result.Order().ToArray();
    }
    private BrightTrialView BrightTrialSnapshot()=>new([..trialPositions],[..trialSeals],trialDie,trialPhase=="move"?TrialDestinations():[],trialPhase,
        trialPhase=="answer"?new(TrialQuestions[trialQuestion].Text,[..trialAnswers]):null,trialCategory,trialLastAnswer,TrialQuestions.Length,trialPhase=="answer"&&!finished?TrialRemaining(Environment.TickCount64):null);
    private void TrialChooseQuestion(int category)
    {
        trialCategory=category;
        trialQuestion=trialDeck!.Draw(category);
        var question=TrialQuestions[trialQuestion];
        int[] order=Enumerable.Range(0,question.Answers.Length).ToArray();
        for(int i=order.Length-1;i>0;i--)
        {
            int j=System.Security.Cryptography.RandomNumberGenerator.GetInt32(i+1);
            (order[i],order[j])=(order[j],order[i]);
        }
        trialAnswers=order.Select(i=>question.Answers[i]).ToArray();
        trialCorrect=Array.IndexOf(order,question.Correct);
        trialAnswerRemaining=TrialAnswerSeconds*1000;
        trialClockAt=Environment.TickCount64;
        trialClockPaused=false;
        trialPhase="answer";
    }
    private void TrialEnd(){trialPhase="roll";trialDie=0;trialQuestion=-1;AdvanceTurn();}
    private bool ApplyBrightTrial(int seat,BoardMove move,out string error)
    {
        error="Choose a valid Bright Trial action.";
        if(finished||!Active(seat))return false;
        if(move.Kind=="concede"){conceded[seat]=true;message=$"Seat {seat+1} conceded.";if(conceded.Count(c=>!c)<=1){finished=true;return true;}if(turn==seat)TrialEnd();return true;}
        if(turn!=seat){error="Wait for your turn.";return false;}
        if(move.Kind=="trial-roll"&&trialPhase=="roll"){trialDie=System.Security.Cryptography.RandomNumberGenerator.GetInt32(1,7);RecordDiceRoll(seat,move,[trialDie]);trialPhase="move";message=$"Seat {seat+1} rolled {trialDie}.";return true;}
        if(move.Kind=="trial-move"&&trialPhase=="move"&&TrialDestinations().Contains(move.Value))
        {
            trialPositions[seat]=move.Value;var p=TrialSpaces[move.Value];
            if(p.Category==-1)trialPhase="category";else TrialChooseQuestion(p.Category);
            return true;
        }
        if(move.Kind=="trial-category"&&trialPhase=="category"&&move.Value is >=0 and <6){TrialChooseQuestion(move.Value);return true;}
        if(move.Kind=="trial-answer"&&trialPhase=="answer"&&move.Value>=0&&move.Value<trialAnswers.Length)
        {
            if(TrialRemaining(Environment.TickCount64)<=0){error="Time to answer has expired.";return false;}
            ResolveTrialAnswer(move.Value==trialCorrect,false);
            return true;
        }
        return false;
    }
    private void ResolveTrialAnswer(bool correct,bool timedOut)
    {
        int seat=turn;
        bool final=trialPositions[seat]==TrialCenter;
        bool awarded=correct&&!final&&(trialSeals[seat]&(1<<trialCategory))==0;
        if(awarded)trialSeals[seat]|=1<<trialCategory;
        int sealCount=System.Numerics.BitOperations.PopCount((uint)trialSeals[seat]);
        scores[seat]=sealCount;
        trialLastAnswer=new(seat,trialCategory,correct,awarded,trialAnswers[trialCorrect],sealCount,timedOut);
        message=$"Seat {seat+1}: {(timedOut?"Time expired":correct?"Correct":"Incorrect")}. Answer: {trialAnswers[trialCorrect]}.";
        if(awarded)message+=$" Earned the {TrialCategories[trialCategory]} seal ({sealCount}/6).";
        else if(correct&&!final)message+=$" {TrialCategories[trialCategory]} seal already collected ({sealCount}/6).";
        if(correct&&final){scores[seat]=7;finished=true;return;}
        if(final)trialPositions[seat]=57;
        TrialEnd();
    }
    private BoardMove ChooseBrightTrialMove(ComputerSkill skill,Random random)
    {
        if(trialPhase=="roll")return new("trial-roll");
        if(trialPhase=="category")
        {
            var missing=Enumerable.Range(0,6).Where(c=>(trialSeals[turn]&(1<<c))==0).ToArray();
            return new("trial-category",skill!=ComputerSkill.Beginner&&missing.Length>0?missing[random.Next(missing.Length)]:random.Next(6));
        }
        if(trialPhase=="answer")
        {
            double chance=skill switch{ComputerSkill.Beginner=>.40,ComputerSkill.Intermediate=>.65,_=>.85};
            return new("trial-answer",random.NextDouble()<chance?trialCorrect:(trialCorrect+1+random.Next(trialAnswers.Length-1))%trialAnswers.Length);
        }
        var moves=TrialDestinations();
        if(skill==ComputerSkill.Beginner)return new("trial-move",moves[random.Next(moves.Length)]);
        int GoalDistance(int from)
        {
            var seen=new HashSet<int>{from};var queue=new Queue<(int,int)>();queue.Enqueue((from,0));
            while(queue.TryDequeue(out var p))
            {
                var n=TrialSpaces[p.Item1];
                if(trialSeals[turn]==63?p.Item1==TrialCenter:n.Category==-1||n.Category>=0&&(trialSeals[turn]&(1<<n.Category))==0)return p.Item2;
                foreach(int next in n.Links)if((next!=TrialCenter||trialSeals[turn]==63)&&seen.Add(next))queue.Enqueue((next,p.Item2+1));
            }
            return 100;
        }
        return new("trial-move",moves.MinBy(GoalDistance));
    }
}




