namespace Poolshark.Core;

public enum ShotEventKind { Contact, Cushion, Pocket }
public readonly record struct ShotEvent(int Tick,ShotEventKind Kind,int Ball,int Other=-1);
public enum BallGroup { Open, Solids, Stripes }
public enum EightBallPhase { Break, OpenTable, Assigned, Finished }
public enum Foul { None, Scratch, NoContact, WrongFirstBall, NoRailOrPocket, IllegalBreak }

public readonly record struct EightBallState(EightBallPhase Phase,int Shooter,BallGroup SeatZero,
    bool BallInHand=false,int? Winner=null,bool PushAvailable=false,bool PushDecision=false,int FoulsZero=0,int FoulsOne=0,int[]? Lives=null,bool MissedCallChoice=false,int ForfeitedMask=0)
{
    public bool Eliminated(int seat)=>Lives is not null && seat>=0 && seat<Lives.Length && Lives[seat]==0;
    public static EightBallState New => new(EightBallPhase.Break,0,BallGroup.Open);
    public BallGroup Group => Shooter==0 || SeatZero==BallGroup.Open ? SeatZero :
        SeatZero==BallGroup.Solids ? BallGroup.Stripes : BallGroup.Solids;
}
public readonly record struct Ruling(EightBallState State,Foul Foul,bool RespotEight=false,bool RespotNine=false,bool RespotTen=false,int[]? Respotted=null,bool Refill=false);

// Explicit house rules, not a claim of WPA tournament compatibility.
public static class EightBall
{
    public static BallGroup GroupOf(int id) => id is >=1 and <=7 ? BallGroup.Solids :
        id is >=9 and <=15 ? BallGroup.Stripes : BallGroup.Open;

    // before contains all object balls on the cloth before the shot.
    // CalledBall and calledPocket identify the declared shot in called-pocket modes.
    public static Ruling Resolve(EightBallState s,IReadOnlySet<int> before,IReadOnlyList<ShotEvent> events,int? calledBall=null,int? calledPocket=null,Skill? skill=null)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(events);
        if(s.Phase==EightBallPhase.Finished) throw new InvalidOperationException("Match finished.");
        if(s.Shooter is not (0 or 1)) throw new ArgumentOutOfRangeException(nameof(s));

        int first=-1;
        for(int i=0;i<events.Count;i++)
            if(events[i] is { Kind: ShotEventKind.Contact } ev && (ev.Ball==0 || ev.Other==0))
            { first=i; break; }

        var pockets=events.Where(e=>e.Kind==ShotEventKind.Pocket).Select(e=>e.Ball).ToHashSet();
        var objectPocket=pockets.Any(id=>id!=0);
        var after=first<0 ? Enumerable.Empty<ShotEvent>() : events.Skip(first+1);
        bool eight=pockets.Contains(8);
        int opponent=1-s.Shooter;
        bool cleared=s.Group!=BallGroup.Open && !before.Any(id=>GroupOf(id)==s.Group);
        var firstBall=first<0 ? -1 : events[first].Ball==0 ? events[first].Other : events[first].Ball;
        var foul=pockets.Contains(0)?Foul.Scratch : first<0?Foul.NoContact:Foul.None;

        if(s.Phase==EightBallPhase.Break)
        {
            // Call-every-ball uses a free break. A scratch still grants ball in hand,
            // but lack of a call, a miss or a dry spread does not.
            if(skill==Skill.CallBallAndPocket && foul!=Foul.Scratch) foul=Foul.None;
            if(skill!=Skill.CallBallAndPocket && foul==Foul.None && !objectPocket &&
                after.Where(e=>e.Kind==ShotEventKind.Cushion && e.Ball!=0).Select(e=>e.Ball).Distinct().Count()<4)
                foul=Foul.IllegalBreak;
            var next=foul==Foul.None && objectPocket?s.Shooter:opponent;
            return new(new(EightBallPhase.OpenTable,next,BallGroup.Open,foul!=Foul.None),foul,eight);
        }

        if(foul==Foul.None)
        {
            bool legalFirst=s.Group==BallGroup.Open ? GroupOf(firstBall)!=BallGroup.Open :
                cleared ? firstBall==8 : GroupOf(firstBall)==s.Group;
            if(!legalFirst) foul=Foul.WrongFirstBall;
            else if(!after.Any(e=>e.Kind is ShotEventKind.Pocket or ShotEventKind.Cushion))
                foul=Foul.NoRailOrPocket;
        }

        // House rule: a scratch loses once the shooter is already on the eight,
        // even if the eight stays up. Clearing the last group ball on this same
        // shot does not count as starting the shot on the eight.
        if(cleared && foul==Foul.Scratch)
            return new(new(EightBallPhase.Finished,s.Shooter,s.SeatZero,Winner:opponent),foul);

        if(eight)
        {
            bool callMatches=skill==Skill.Slop || calledBall==8 &&
                (skill is null || events.Any(e=>e.Kind==ShotEventKind.Pocket&&e.Ball==8&&e.Other==calledPocket));
            int winner=cleared && callMatches && foul==Foul.None?s.Shooter:opponent;
            return new(new(EightBallPhase.Finished,s.Shooter,s.SeatZero,Winner:winner),foul);
        }
        if(foul!=Foul.None) return new(s with { Shooter=opponent,BallInHand=true },foul);

        if(skill==Skill.CallBallAndPocket)
        {
            var calledGroup=calledBall.HasValue?GroupOf(calledBall.Value):BallGroup.Open;
            bool correct=calledGroup!=BallGroup.Open && (s.Group==BallGroup.Open||s.Group==calledGroup) &&
                events.Any(e=>e.Kind==ShotEventKind.Pocket && e.Ball==calledBall && e.Other==calledPocket);
            // A missed call is a loss of turn, not a foul. Incidental balls stay down.
            if(!correct) return new(s with {Shooter=opponent,BallInHand=false},Foul.None);
            if(s.Group==BallGroup.Open)
                return new(new(EightBallPhase.Assigned,s.Shooter,s.Shooter==0?calledGroup:
                    calledGroup==BallGroup.Solids?BallGroup.Stripes:BallGroup.Solids),Foul.None);
            return new(s with { BallInHand=false },Foul.None);
        }
        var group=s.Group;
        var seatZero=s.SeatZero;
        if(group==BallGroup.Open)
        {
            bool solids=pockets.Any(id=>GroupOf(id)==BallGroup.Solids);
            bool stripes=pockets.Any(id=>GroupOf(id)==BallGroup.Stripes);
            if(solids!=stripes)
            {
                group=solids?BallGroup.Solids:BallGroup.Stripes;
                seatZero=s.Shooter==0?group:solids?BallGroup.Stripes:BallGroup.Solids;
            }
        }
        bool keep=group==BallGroup.Open?objectPocket:pockets.Any(id=>GroupOf(id)==group);
        return new(new(seatZero==BallGroup.Open?EightBallPhase.OpenTable:EightBallPhase.Assigned,
            keep?s.Shooter:opponent,seatZero),Foul.None);
    }
}


