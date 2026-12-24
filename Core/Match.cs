namespace Poolshark.Core;

// Shared pool coordinator. The pure rules evaluator has no dependency on UI or transport.
public sealed class Match
{
    public Practice Table { get; } = new();
    public MatchOptions Options { get; private set; }
    public Match(MatchOptions options=default) { Configure(options); }
    public EightBallState State { get; private set; } = EightBallState.New;
    public Ruling? LastRuling { get; private set; }
    public bool NeedsPlacement { get; private set; }
    public bool Aborted { get; private set; }
    private readonly int[] timeouts=new int[8];
    public PoolStats[] Statistics { get; private set; }=[];
    private int statsSeat;
    public double TimeLeft { get; private set; }
    public int Timeouts(int seat) => timeouts[seat];
    public int? LastTimedOutSeat { get; private set; }
    private HashSet<int>? before;
    private int? call,callPocket;
    private bool pushed;
    public bool CanCallEight => Options.Game==GameKind.EightBall && State.Phase==EightBallPhase.Assigned &&
        !Table.Balls.Any(b=>!b.Pocketed && EightBall.GroupOf(b.Id)==State.Group);
    public bool CanShoot => !Aborted && !NeedsPlacement && !State.PushDecision && State.Phase!=EightBallPhase.Finished &&
        !Table.Active && !Table.Cue.Pocketed;

    public bool Shoot(double angle,double power,V offset,bool calledEight,int? ball=null,int? pocket=null,bool push=false,double elevation=0,int? physicalSeat=null)
    {
        if(!CanShoot) return false;
        if(push && !State.PushAvailable) return false;
        before=Table.Balls.Where(b=>b.Id!=0&&!b.Pocketed).Select(b=>b.Id).ToHashSet();
        call=ball??(calledEight&&CanCallEight?8:null);
        callPocket=pocket;
        pushed=push;
        if(Options.Game==GameKind.EightBall && State.Phase!=EightBallPhase.Break &&
           (Options.Skill==Skill.CallBallAndPocket || Options.Skill==Skill.CallEightPocket&&CanCallEight))
        {
            bool eligible=CanCallEight?call==8:call is int id && before.Contains(id) && id!=8 &&
                (State.Group==BallGroup.Open || EightBall.GroupOf(id)==State.Group);
            if(!eligible || pocket is not (>=0 and <6)) { before=null; return false; }
        }
        if(Options.Game==GameKind.TenBall&&State.Phase!=EightBallPhase.Break&&!push&&
           (call is not int target||!before.Contains(target)||target==10&&before.Count>1||pocket is not (>=0 and <6)))
        { before=null;return false; }
        if(Table.Shoot(angle,power,offset,elevation))
        {
            statsSeat=physicalSeat is int index&&index>=0&&index<Statistics.Length?index:State.Shooter;
            timeouts[State.Shooter]=0;
            LastTimedOutSeat=null;
            return true;
        }
        before=null;
        return false;
    }

    public void Step()
    {
        if(!Table.Active) return;
        Table.Step();
        if(Table.Active || before is null) return;
        if(Table.TimedOut)
        {
            Aborted=true;
            before=null;
            return;
        }
        var ruling=PoolVariants.Resolve(Options,State,before,Table.Events,call,callPocket,pushed);
        // Incidental pots, missed calls and a losing eight do not extend a scoring streak.
        bool scoring=Options.Game==GameKind.LastCueStanding||ruling.State.Winner==State.Shooter||
            (ruling.State.Winner==null&&ruling.State.Shooter==State.Shooter);
        Statistics[statsSeat]=Statistics[statsSeat].Record(Table.Events,ruling,scoring);
        before=null;
        if(ruling.RespotEight && !Table.RespotEight() || ruling.RespotNine && !Table.Respot(9)||
           ruling.RespotTen&&!Table.Respot(10)||ruling.Respotted?.Any(id=>!Table.Respot(id))==true)
        {
            Aborted=true;
            return;
        }
        if(ruling.Refill)Table.RefillRack(Options.Game);
        State=ruling.State;
        LastRuling=ruling;
        NeedsPlacement=State.BallInHand;
        TimeLeft=Options.ShotClockSeconds;
    }

    public bool PlaceCue(V position)
    {
        if(Options.RotationPool && State.Phase==EightBallPhase.Break && position.X>Practice.Width/4) return false;
        if(Aborted || !NeedsPlacement || !Table.PlaceCue(position)) return false;
        NeedsPlacement=false;
        State=State with { BallInHand=false };
        return true;
    }

    public bool DecidePush(bool passBack)
    {
        if(Aborted || Table.Active || !State.PushDecision) return false;
        State=State with { PushDecision=false, MissedCallChoice=false, Shooter=passBack?1-State.Shooter:State.Shooter };
        TimeLeft=Options.ShotClockSeconds;
        return true;
    }
    public bool Forfeit(int side)
    {
        if(Options.PartyPool&&State.Lives is { } lives)
        {
            if(side<0||side>=lives.Length||lives[side]==0||Table.Active||Aborted||State.Winner!=null)return false;
            var remaining=(int[])lives.Clone(); remaining[side]=0;
            if(Options.Game==GameKind.Cutthroat)
                for(int id=side*5+1;id<=side*5+5;id++) Table.EditBall(id,null);
            State=PoolVariants.PartyTurn(State,remaining,side!=State.Shooter,NeedsPlacement) with
                {ForfeitedMask=State.ForfeitedMask|(1<<side)};
            NeedsPlacement=State.BallInHand;
            return true;
        }
        if(side is not (0 or 1)||Table.Active||Aborted||State.Phase==EightBallPhase.Finished) return false;
        State=State with { Phase=EightBallPhase.Finished,Winner=1-side,BallInHand=false,PushAvailable=false,PushDecision=false };
        NeedsPlacement=false;
        return true;
    }

    // The host supplies elapsed time. Physics ticks, aim updates and cue placement
    // never reset a running clock; only a new shot opportunity does.
    public bool AdvanceClock(double elapsed,int? physicalSeat=null)
    {
        if(Options.ShotClockSeconds==0 || Table.Active || Aborted ||
           State.Phase==EightBallPhase.Finished || !double.IsFinite(elapsed) || elapsed<=0) return false;
        TimeLeft=Math.Max(0,TimeLeft-elapsed);
        if(TimeLeft>0) return false;
        int expired=State.Shooter,opponent=1-expired;
        LastTimedOutSeat=expired;
        LastRuling=null;
        int seat=physicalSeat is int player&&player>=0&&player<Statistics.Length?player:expired;
        Statistics[seat]=Statistics[seat] with {Run=0};
        if(Options.PartyPool&&State.Lives is { } lives)
        {
            var remaining=(int[])lives.Clone();
            if(Options.Game==GameKind.LastCueStanding)remaining[expired]--;
            State=PoolVariants.PartyTurn(State,remaining,false,NeedsPlacement);
            NeedsPlacement=State.BallInHand;
            TimeLeft=Options.ShotClockSeconds;
        }
        else if(++timeouts[expired]>=3)
        {
            State=State with {Phase=EightBallPhase.Finished,Winner=opponent,PushDecision=false,PushAvailable=false,BallInHand=false};
            NeedsPlacement=false;
        }
        else
        {
            State=State with {Shooter=opponent,PushDecision=false,MissedCallChoice=false,PushAvailable=false,BallInHand=NeedsPlacement};
            TimeLeft=Options.ShotClockSeconds;
        }
        return true;
    }

    public void Configure(MatchOptions options)
    {
        if(!options.Valid) throw new ArgumentOutOfRangeException(nameof(options));
        Options=options;
        Rack();
    }

    public void Rack(int breaker=0)
    {
        Table.Rack(Options.Game);
        Table.ConfigureConditions(Options.Cloth,Options.Pockets);
        Statistics=Enumerable.Repeat(new PoolStats(),Options.SeatsRequired).ToArray();
        int[]? lives=Options.Game switch
        {
            GameKind.Cutthroat=>[5,5,5],
            GameKind.LastCueStanding=>Enumerable.Repeat(3,Options.SeatsRequired).ToArray(),
            _=>null
        };
        State=EightBallState.New with {Shooter=breaker,Lives=lives}; LastRuling=null;
        NeedsPlacement=Options.RotationPool; Aborted=false; before=null; call=callPocket=null; pushed=false;
        if(NeedsPlacement) State=State with { BallInHand=true };
        Array.Clear(timeouts); LastTimedOutSeat=null; TimeLeft=Options.ShotClockSeconds;
    }
}



