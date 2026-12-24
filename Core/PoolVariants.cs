namespace Poolshark.Core;

public static class PoolVariants
{
    public static Ruling Resolve(MatchOptions options,EightBallState state,IReadOnlySet<int> before,
        IReadOnlyList<ShotEvent> events,int? calledBall=null,int? calledPocket=null,bool pushOut=false)
    {
        return options.Game switch
        {
            GameKind.EightBall=>EightBall.Resolve(state,before,events,calledBall,calledPocket,options.Skill),
            GameKind.NineBall=>NineBall.Resolve(state,before,events,pushOut),
            GameKind.TenBall=>TenBall(state,before,events,calledBall,calledPocket,pushOut),
            GameKind.Cutthroat=>Cutthroat(state,before,events),
            GameKind.LastCueStanding=>Survival(state,before,events),
            _=>throw new ArgumentOutOfRangeException(nameof(options))
        };
    }

    private static Ruling TenBall(EightBallState state,IReadOnlySet<int> before,IReadOnlyList<ShotEvent> events,
        int? calledBall,int? calledPocket,bool push)
    {
        bool breaking=state.Phase==EightBallPhase.Break;
        bool tenDown=events.Any(e=>e.Kind==ShotEventKind.Pocket&&e.Ball==10);
        // Share the rotation foul rules, including three consecutive fouls.
        var result=NineBall.ResolveRotation(state,before,events,push);
        var next=result.State;
        if(result.Foul!=Foul.None||breaking||next.PushDecision)return result with {RespotTen=tenDown};
        bool made=events.Any(e=>e.Kind==ShotEventKind.Pocket&&e.Ball==calledBall&&e.Other==calledPocket);
        if(tenDown&&before.Count==1&&made)
            return new(next with {Phase=EightBallPhase.Finished,Winner=state.Shooter},Foul.None);
        bool wrongPot=!made&&events.Any(e=>e.Kind==ShotEventKind.Pocket&&e.Ball!=0);
        return new(next with {Shooter=made?state.Shooter:1-state.Shooter,PushDecision=wrongPot,MissedCallChoice=wrongPot},
            Foul.None,RespotTen:tenDown);
    }

    public static int NextActive(int[] lives,int from)
    {
        for(int i=1;i<=lives.Length;i++)
        {
            int candidate=(from+i)%lives.Length;
            if(lives[candidate]>0)return candidate;
        }
        return from;
    }

    public static EightBallState PartyTurn(EightBallState state,int[] lives,bool keep,bool placement)
    {
        int next=keep&&lives[state.Shooter]>0?state.Shooter:NextActive(lives,state.Shooter);
        bool finished=lives.Count(x=>x>0)==1;
        return state with {Lives=lives,Shooter=next,Winner=finished?next:null,BallInHand=placement&&!finished,
            Phase=finished?EightBallPhase.Finished:EightBallPhase.OpenTable};
    }

    public static int CutthroatGroup(int ball)=>(ball-1)/5;

    private static Ruling Cutthroat(EightBallState state,IReadOnlySet<int> before,IReadOnlyList<ShotEvent> events)
    {
        var pots=events.Where(e=>e.Kind==ShotEventKind.Pocket).Select(e=>e.Ball).ToHashSet();
        var remaining=before.Except(pots).ToHashSet();
        bool scratch=pots.Contains(0);
        bool contacted=events.Any(e=>e.Kind==ShotEventKind.Contact&&(e.Ball==0||e.Other==0));
        var foul=scratch?Foul.Scratch:!contacted?Foul.NoContact:Foul.None;
        var spotted=new List<int>();
        if(scratch||remaining.Count==0)
        {
            // A last-ball sweep that leaves nobody alive also brings opponents back.
            for(int i=0;i<3;i++)
            {
                if(i==state.Shooter||(state.ForfeitedMask&(1<<i))!=0)continue;
                int id=Enumerable.Range(5*i+1,5).FirstOrDefault(b=>!remaining.Contains(b));
                if(id==0)continue;
                remaining.Add(id);
                spotted.Add(id);
            }
        }
        int[] lives=new int[3];
        foreach(int id in remaining)lives[CutthroatGroup(id)]++;
        bool keep=foul==Foul.None&&pots.Any(id=>id>0&&CutthroatGroup(id)!=state.Shooter);
        return new(PartyTurn(state,lives,keep,foul!=Foul.None),foul,Respotted:spotted.ToArray());
    }

    private static Ruling Survival(EightBallState state,IReadOnlySet<int> before,IReadOnlyList<ShotEvent> events)
    {
        int[] lives=(int[])state.Lives!.Clone();
        var pots=events.Where(e=>e.Kind==ShotEventKind.Pocket).Select(e=>e.Ball).ToHashSet();
        bool scratch=pots.Remove(0);
        int penalty=scratch?2:pots.Count==0?1:0;
        lives[state.Shooter]=Math.Max(0,lives[state.Shooter]-penalty);
        var next=PartyTurn(state,lives,false,scratch);
        return new(next,scratch?Foul.Scratch:Foul.None,Refill:next.Winner is null&&before.All(pots.Contains));
    }
}

// Per-physical-seat totals for one rack. A run counts consecutive scoring shots.
public sealed record PoolStats(int Shots=0,int ScoringShots=0,int Pots=0,int Scratches=0,int Banks=0,int Run=0,int BestRun=0)
{
    public PoolStats Record(IReadOnlyList<ShotEvent> events,Ruling ruling,bool eligible=true)
    {
        int pots=0,banks=0;
        var rails=new HashSet<int>();
        foreach(var e in events)
        {
            if(e.Kind==ShotEventKind.Cushion)rails.Add(e.Ball);
            if(e.Kind!=ShotEventKind.Pocket||e.Ball==0)continue;
            if(e.Ball==8&&ruling.RespotEight||e.Ball==9&&ruling.RespotNine||e.Ball==10&&ruling.RespotTen||
               ruling.Respotted?.Contains(e.Ball)==true)continue;
            pots++;
            if(rails.Contains(e.Ball))banks++;
        }
        bool scored=eligible&&pots>0&&ruling.Foul==Foul.None&&!ruling.State.PushDecision;
        int run=scored?Run+1:0;
        return new(Shots+1,ScoringShots+(scored?1:0),Pots+pots,Scratches+(ruling.Foul==Foul.Scratch?1:0),
            Banks+(scored?banks:0),run,Math.Max(run,BestRun));
    }
}
