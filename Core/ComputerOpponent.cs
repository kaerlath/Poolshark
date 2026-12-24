using System.Diagnostics;

namespace Poolshark.Core;

public enum ComputerSkill { Beginner, Intermediate, Advanced }
public sealed record ComputerShot(double Angle,double Speed,V English,double Elevation,int Ball,int Pocket,string Intent);

/// <summary>Evaluates a copy of the board. It never mutates the live match or bypasses its rules.</summary>
public static class ComputerOpponent
{
    private const double Diameter=2*Practice.Radius;
    private static V Position(BallFrame b)=>new(b.X,b.Y);
    private static double Angle(V v)=>Math.Atan2(v.Y,v.X);
    private static double Bound(double a)=>Math.IEEERemainder(a,2*Math.PI);
    private static V Pocket(int index)=>Practice.Pockets[index];
    private static int NearestPocket(V p)=>Enumerable.Range(0,6).MinBy(i=>(Pocket(i)-p).Length);
    private const int TrialTickLimit=7800;

    private static Practice Copy(TableFrame frame)
    {
        var table=new Practice();
        table.ShowFrame(frame);
        return table;
    }
    private static BallFrame[] Targets(TableFrame frame)
    {
        var live=frame.Balls.Where(b=>b.Id>0&&!b.Pocketed).ToArray();
        if(frame.Options.RotationPool) return live.OrderBy(b=>b.Id).Take(1).ToArray();
        if(frame.Options.Game==GameKind.LastCueStanding)return live;
        if(frame.Options.Game==GameKind.Cutthroat)
            return live.Where(b=>PoolVariants.CutthroatGroup(b.Id)!=frame.State.Shooter).ToArray();
        return live.Where(b=>frame.CanCallEight?b.Id==8:b.Id!=8&&
            (frame.State.Group==BallGroup.Open||EightBall.GroupOf(b.Id)==frame.State.Group)).ToArray();
    }
    private static bool Clear(V a,V b,IEnumerable<BallFrame> balls,int target)
    {
        var delta=b-a; double squared=delta.Dot(delta);
        if(squared<1e-9) return true;
        foreach(var ball in balls)
        {
            if(ball.Id==0||ball.Id==target||ball.Pocketed) continue;
            var gap=Position(ball)-a;
            double t=Math.Clamp(gap.Dot(delta)/squared,0,1);
            if((gap-delta*t).Length<Diameter+.001) return false;
        }
        return true;
    }
    private static bool Inside(V p)=>p.X>=Practice.Radius&&p.X<=Practice.Width-Practice.Radius&&
        p.Y>=Practice.Radius&&p.Y<=Practice.Height-Practice.Radius;

    public static V? Placement(TableFrame frame,ComputerSkill skill)
    {
        var table=Copy(frame);
        if(frame.State.Phase==EightBallPhase.Break)
            foreach(double y in new[]{.5,.39,.61,.28,.72})
            {
                var v=new V(Practice.Width*.25,Practice.Height*y);
                if(table.PlaceCue(v)) return v;
            }
        var targets=Targets(frame);
        var candidates=new List<V>();
        foreach(var ball in targets)
            foreach(int pocket in Enumerable.Range(0,6))
            {
                var p=Position(ball);
                var away=(p-Pocket(pocket)).Unit;
                double gap=skill==ComputerSkill.Beginner?.30:.20;
                candidates.Add(p+away*(Diameter+gap));
            }
        var grid=from x in Enumerable.Range(1,17) from y in Enumerable.Range(1,9)
            select new V(Practice.Width*x/18,Practice.Height*y/10);
        foreach(var v in candidates.Concat(grid)
                     .Where(p=>frame.State.Phase!=EightBallPhase.Break||p.X<=Practice.Width/4)
                     .OrderByDescending(p=>BestLook(p,targets,frame.Balls)))
            if(table.PlaceCue(v)) return v;
        return null;
    }

    public static bool ReturnPush(TableFrame frame) =>
        !Targets(frame).Any(b=>Clear(Position(frame.Balls[0]),Position(b),frame.Balls,b.Id));

    // The limit is dual: a capped number of trials and a short wall-clock budget.
    public static ComputerShot Plan(TableFrame frame,ComputerSkill skill,int seed,CancellationToken stop=default)
    {
        stop.ThrowIfCancellationRequested();
        var rng=new Random(seed);
        var cue=Position(frame.Balls[0]);
        var legal=Targets(frame);
        var target=legal.OrderBy(b=>(Position(b)-cue).Length).FirstOrDefault();
        if(frame.State.Phase==EightBallPhase.Break)
        {
            var apex=frame.Balls.Where(b=>b.Id>0&&!b.Pocketed).MinBy(b=>b.X);
            var heading=apex is null?0:Angle(Position(apex)-cue);
            return new(Bound(heading+Noise(rng)*.012),skill==ComputerSkill.Beginner?3.6:4.5,default,0,apex?.Id??1,0,"Breaking the rack");
        }
        if(target is null) return new(0,.6,default,0,1,0,"Trying for a legal hit");
        var layout=Copy(frame);
        var watch=Stopwatch.StartNew();
        int budget=skill switch {ComputerSkill.Beginner=>6,ComputerSkill.Intermediate=>16,_=>30};
        double ms=skill switch {ComputerSkill.Beginner=>140,ComputerSkill.Intermediate=>290,_=>520};
        var regular=new List<(ComputerShot Shot,double Rank)>();
        var banks=new List<(ComputerShot Shot,double Rank)>();
        var curves=new List<(ComputerShot Shot,double Rank)>();
        var bendCache=new Dictionary<(int Range,int Shape),(double Speed,double Bend)>();
        foreach(var b in legal)
        {
            var objectBall=Position(b);
            var delta=objectBall-cue;
            bool direct=Clear(cue,objectBall,frame.Balls,b.Id);
            regular.Add((new(Angle(delta),skill==ComputerSkill.Beginner?1.25:.85,default,0,b.Id,NearestPocket(objectBall),
                direct?"Playing for a legal hit":"Trying for a legal hit"),direct?.15:-4));
            for(int pocket=0;pocket<6;pocket++)
            {
                var toPocket=Pocket(pocket)-objectBall;
                var ghost=objectBall-toPocket.Unit*Diameter;
                var line=ghost-cue;
                var cut=line.Unit.Dot(toPocket.Unit);
                bool clear=Clear(cue,ghost,frame.Balls,b.Id);
                bool open=Clear(objectBall,Pocket(pocket),frame.Balls,b.Id);
                if(!Inside(ghost)||!open||cut<(skill==ComputerSkill.Beginner?.86:.22)) continue;
                double speed=Math.Clamp(.75+(line.Length+toPocket.Length)*.66/Math.Max(.45,cut),.80,3.65);
                double rank=2.5*cut-.35*toPocket.Length-.18*line.Length;
                if(clear)
                {
                    regular.Add((new(Angle(line),speed,default,0,b.Id,pocket,"Lining up a pot"),rank));
                    if(skill!=ComputerSkill.Beginner)
                    {
                        regular.Add((new(Angle(line),speed*.92,new(0,-.26),0,b.Id,pocket,"Using draw for position"),rank-.25));
                        regular.Add((new(Angle(line),speed,new(0,.30),0,b.Id,pocket,"Using follow for position"),rank-.30));
                    }
                }
                else if(skill==ComputerSkill.Advanced)
                    AddCurves(ghost,b.Id,pocket,rank);
            }
            if(!direct&&skill==ComputerSkill.Advanced) AddCurves(objectBall,b.Id,NearestPocket(objectBall),-.6);
            if(skill==ComputerSkill.Beginner) continue;
            for(int rail=0;rail<4;rail++)
            {
                // Kick the cue ball off one cushion toward a legal first contact.
                bool x=rail<2;
                double wall=rail switch{0 or 2=>Practice.Radius,1=>Practice.Width-Practice.Radius,_=>Practice.Height-Practice.Radius};
                var mirror=x?new V(2*wall-objectBall.X,objectBall.Y):new V(objectBall.X,2*wall-objectBall.Y);
                var line=mirror-cue;
                double component=x?line.X:line.Y;
                if(Math.Abs(component)<1e-8) continue;
                var point=cue+line*((wall-(x?cue.X:cue.Y))/component);
                if(Inside(point+new V((x&&rail==0?.001:x?-.001:0),(!x&&rail==2?.001:!x?-.001:0)))&&
                    Clear(cue,point,frame.Balls,b.Id)&&Clear(point,objectBall,frame.Balls,b.Id))
                    banks.Add((new(Angle(line),Math.Clamp(1.1+line.Length*.51,1.25,3.4),default,0,b.Id,NearestPocket(objectBall),
                        "Trying a one-cushion kick"),.12-.1*line.Length));
                for(int p=0;p<6;p++)
                {
                    var sink=Pocket(p);
                    if(Math.Abs(wall-(x?sink.X:sink.Y))<.08) continue;
                    var reflected=x?new V(2*wall-sink.X,sink.Y):new V(sink.X,2*wall-sink.Y);
                    var path=reflected-objectBall;
                    double normal=x?path.X:path.Y;
                    if(Math.Abs(normal)<1e-8) continue;
                    var bounce=objectBall+path*((wall-(x?objectBall.X:objectBall.Y))/normal);
                    var ghost=objectBall-path.Unit*Diameter;
                    var entry=ghost-cue;
                    double cut=entry.Unit.Dot(path.Unit);
                    if(cut<.55||!Inside(ghost)||!Clear(cue,ghost,frame.Balls,b.Id)||
                        !Clear(objectBall,bounce,frame.Balls,b.Id)||!Clear(bounce,sink,frame.Balls,b.Id)) continue;
                    banks.Add((new(Angle(entry),Math.Clamp(1+(entry.Length+path.Length)*.73/cut,1.3,3.8),default,0,b.Id,p,
                        "Trying a one-cushion bank"),.66*cut-.16*path.Length));
                }
            }
        }
        void AddCurves(V aim,int ball,int pocket,double rank)
        {
            if(watch.Elapsed.TotalMilliseconds>ms*.30) return;
            var delta=aim-cue;
            double distance=delta.Length;
            if(distance<.12||distance>2.20) return;
            int range=(int)Math.Round(distance*40);
            for(int shape=0;shape<2;shape++)
            {
                var key=(range,shape);
                var lift=shape==0?.78:.98;
                if(!bendCache.TryGetValue(key,out var bend))
                {
                    double nominal=range/40d;
                    double speed=Math.Clamp(1.05+nominal*.64+shape*.14,1.15,2.65);
                    bend=(speed,MeasureBend(layout.MotionPhysics,nominal,speed,lift,stop));
                    bendCache.Add(key,bend);
                }
                if(double.IsNaN(bend.Bend)) continue;
                foreach(int sign in new[]{-1,1})
                    curves.Add((new(Bound(Angle(delta)-sign*bend.Bend),bend.Speed,
                        new(sign*.39,0),lift,ball,pocket,"Trying a massé around traffic"),rank-.22-shape*.03));
            }
        }

        // Reserve a slice of the trial budget for alternative routes. A crowded
        // table shouldn't consume the whole search on low-value straight shots.
        var directTrials=regular.OrderByDescending(t=>t.Rank).Take(skill==ComputerSkill.Advanced?16:skill==ComputerSkill.Intermediate?11:6);
        var curvedTrials=curves.OrderByDescending(t=>t.Rank).Take(9);
        var bankTrials=banks.OrderByDescending(t=>t.Rank).Take(5);
        var bankAndCurve=bankTrials.Take(2).Concat(curvedTrials).Concat(bankTrials.Skip(2));
        var candidates=directTrials.Take(4).Concat(bankAndCurve.Take(5)).Concat(directTrials.Skip(4)).Concat(bankAndCurve.Skip(5));
        var original=frame.Balls.Where(b=>b.Id>0&&!b.Pocketed).Select(b=>b.Id).ToHashSet();
        ComputerShot chosen=new(Angle(Position(target)-cue),1.25,default,0,target.Id,NearestPocket(Position(target)),"Trying for a legal hit");
        double best=double.NegativeInfinity;
        foreach(var item in candidates.Take(budget))
        {
            stop.ThrowIfCancellationRequested();
            if(watch.Elapsed.TotalMilliseconds>=ms) break;
            var trial=layout.CopyLayout();
            var shot=item.Shot;
            if(!trial.Shoot(shot.Angle,shot.Speed,shot.English,shot.Elevation)) continue;
            for(int i=0;i<TrialTickLimit&&trial.Active;i++)
            {
                if((i&63)==0)
                {
                    stop.ThrowIfCancellationRequested();
                    if(watch.Elapsed.TotalMilliseconds>=ms) break;
                }
                trial.Step();
            }
            if(trial.Active||trial.TimedOut) continue;
            var result=PoolVariants.Resolve(frame.Options,frame.State,original,trial.Events,shot.Ball,shot.Pocket);
            var value=Score(frame,trial,result,skill)+item.Rank*.17;
            if(value<=best) continue;
            best=value;
            chosen=skill!=ComputerSkill.Beginner&&frame.Options.Game!=GameKind.LastCueStanding&&
                result.Foul==Foul.None&&result.State.Winner is null&&
                result.State.Shooter!=frame.State.Shooter&&shot.Intent=="Playing for a legal hit"
                ?shot with {Intent="Looking for a safety"}:shot;
        }
        double error=skill switch {ComputerSkill.Beginner=>.030,ComputerSkill.Intermediate=>.012,_=>.005};
        return chosen with {Angle=Bound(chosen.Angle+Noise(rng)*error),
            Speed=Math.Clamp(chosen.Speed*(1+Noise(rng)*error*4),.05,5)};
    }

    private static double MeasureBend(Physics cloth,double distance,double speed,double lift,CancellationToken stop)
    {
        var ball=new Ball(0,default);
        (ball.Velocity,ball.Spin)=cloth.Strike(0,speed,new(.39,0),lift);
        for(int i=0;i<1800&&ball.Moving;i++)
        {
            if((i&63)==0) stop.ThrowIfCancellationRequested();
            var previous=ball.Position;
            cloth.Cloth(ball,Practice.StepSeconds);
            if(ball.Position.Length>=distance)
            {
                var step=ball.Position-previous;
                return Angle(previous+step*Math.Clamp((distance-previous.Length)/
                    Math.Max(1e-9,ball.Position.Length-previous.Length),0,1));
            }
        }
        return double.NaN;
    }

    private static double Noise(Random r)=>r.NextDouble()+r.NextDouble()-1;
    private static double Score(TableFrame frame,Practice trial,Ruling result,ComputerSkill skill)
    {
        int shooter=frame.State.Shooter;
        if(result.State.Winner is int winner) return winner==shooter?140:-140;
        if(result.State.Eliminated(shooter))return -130;
        if(result.Foul!=Foul.None) return result.Foul==Foul.Scratch?-34:-21;
        if(frame.State.Phase==EightBallPhase.Break) return 1;
        bool kept=result.State.Shooter==shooter;
        int potted=trial.Events.Count(e=>e.Kind==ShotEventKind.Pocket&&e.Ball>0);
        double score=kept?12+potted:0;
        if(frame.Options.Game==GameKind.LastCueStanding)
            score=potted>0?12+potted:-10;
        if(frame.Options.Game==GameKind.Cutthroat)
        {
            int lost=trial.Events.Count(e=>e.Kind==ShotEventKind.Pocket&&e.Ball>0&&PoolVariants.CutthroatGroup(e.Ball)==shooter);
            score+=(potted-lost)*2-lost*8;
        }
        if(skill==ComputerSkill.Beginner) return score;
        var balls=trial.Balls.Select(b=>new BallFrame(b.Id,b.Position.X,b.Position.Y,b.Pocketed,0,0,0,1)).ToArray();
        bool onEight=frame.Options.Game==GameKind.EightBall&&result.State.Phase==EightBallPhase.Assigned&&
            !balls.Any(b=>!b.Pocketed&&EightBall.GroupOf(b.Id)==result.State.Group);
        var next=frame with { Balls=balls,State=result.State,CanCallEight=onEight };
        double position=BestLook(trial.Cue.Position,Targets(next),balls);
        return score+(kept?position*(skill==ComputerSkill.Advanced?2.2:1.2):-position*(skill==ComputerSkill.Advanced?1.4:.35));
    }
    private static double BestLook(V cue,IEnumerable<BallFrame> targets,BallFrame[] balls)
    {
        double best=0;
        foreach(var target in targets)
        {
            var p=Position(target);
            for(int i=0;i<6;i++)
            {
                var sink=Pocket(i)-p;
                var ghost=p-sink.Unit*Diameter;
                var cueLine=ghost-cue;
                double cut=cueLine.Unit.Dot(sink.Unit);
                if(cut<.35||!Inside(ghost)||!Clear(cue,ghost,balls,target.Id)||!Clear(p,Pocket(i),balls,target.Id)) continue;
                best=Math.Max(best,cut/(.75+.28*(cueLine.Length+sink.Length)));
            }
        }
        return best;
    }
}
