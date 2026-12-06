namespace Poolshark.Core;

// Local two-seat coordinator. The pure rules evaluator has no dependency on UI or transport.
public sealed class Match
{
    public Practice Table { get; } = new();
    public MatchOptions Options { get; private set; }
    public Match(MatchOptions options=default) { Configure(options); }
    public EightBallState State { get; private set; } = EightBallState.New;
    public Ruling? LastRuling { get; private set; }
    public bool NeedsPlacement { get; private set; }
    public bool Aborted { get; private set; }
    private readonly int[] timeouts=new int[2];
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

    public bool Shoot(double angle,double power,V offset,bool calledEight,int? ball=null,int? pocket=null,bool push=false,double elevation=0)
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
        if(Table.Shoot(angle,power,offset,elevation))
        {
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
        var ruling=Options.Game==GameKind.NineBall?NineBall.Resolve(State,before,Table.Events,pushed):
            EightBall.Resolve(State,before,Table.Events,call,callPocket,Options.Skill);
        before=null;
        if(ruling.RespotEight && !Table.RespotEight() || ruling.RespotNine && !Table.Respot(9))
        {
            Aborted=true;
            return;
        }
        State=ruling.State;
        LastRuling=ruling;
        NeedsPlacement=State.BallInHand;
        TimeLeft=Options.ShotClockSeconds;
    }

    public bool PlaceCue(V position)
    {
        if(Options.Game==GameKind.NineBall && State.Phase==EightBallPhase.Break && position.X>Practice.Width/4) return false;
        if(Aborted || !NeedsPlacement || !Table.PlaceCue(position)) return false;
        NeedsPlacement=false;
        State=State with { BallInHand=false };
        return true;
    }

    public bool DecidePush(bool passBack)
    {
        if(Aborted || Table.Active || !State.PushDecision) return false;
        State=State with { PushDecision=false, Shooter=passBack?1-State.Shooter:State.Shooter };
        TimeLeft=Options.ShotClockSeconds;
        return true;
    }
    public bool Forfeit(int side)
    {
        if(side is not (0 or 1)||Table.Active||Aborted||State.Phase==EightBallPhase.Finished) return false;
        State=State with { Phase=EightBallPhase.Finished,Winner=1-side,BallInHand=false,PushAvailable=false,PushDecision=false };
        NeedsPlacement=false;
        return true;
    }

    // The host supplies elapsed time. Physics ticks, aim updates and cue placement
    // never reset a running clock; only a new shot opportunity does.
    public bool AdvanceClock(double elapsed)
    {
        if(Options.ShotClockSeconds==0 || Table.Active || Aborted ||
           State.Phase==EightBallPhase.Finished || !double.IsFinite(elapsed) || elapsed<=0) return false;
        TimeLeft=Math.Max(0,TimeLeft-elapsed);
        if(TimeLeft>0) return false;
        int expired=State.Shooter,opponent=1-expired;
        LastTimedOutSeat=expired;
        LastRuling=null;
        if(++timeouts[expired]>=3)
        {
            State=State with {Phase=EightBallPhase.Finished,Winner=opponent,PushDecision=false,PushAvailable=false,BallInHand=false};
            NeedsPlacement=false;
        }
        else
        {
            State=State with {Shooter=opponent,PushDecision=false,PushAvailable=false,BallInHand=NeedsPlacement};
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
        Table.Rack(Options.Game); State=EightBallState.New with {Shooter=breaker}; LastRuling=null;
        NeedsPlacement=Options.Game==GameKind.NineBall; Aborted=false; before=null; call=callPocket=null; pushed=false;
        if(NeedsPlacement) State=State with { BallInHand=true };
        Array.Clear(timeouts); LastTimedOutSeat=null; TimeLeft=Options.ShotClockSeconds;
    }
}



