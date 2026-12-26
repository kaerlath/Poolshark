using Poolshark.Core;

static class PhysicsUpgradeChecks
{
    private static void Check(bool valid,string message)
    {
        if(!valid) throw new Exception(message);
    }

    private static Practice EmptyTable(V cue)
    {
        var table=new Practice();
        foreach(var ball in table.Balls.Skip(1)) ball.Pocketed=true;
        Check(table.PlaceCue(cue),"Valid test cue position");
        return table;
    }

    private static Ball SetTarget(Practice table,int index,V position)
    {
        Ball ball=table.Balls[index];
        ball.Position=position;
        ball.Pocketed=false;
        return ball;
    }

    private static void CheckEvents()
    {
        const double diameter=2*Practice.Radius;
        V start=new(.70,.40);
        var skim=EmptyTable(start);
        // The cue ball is clear of the target both before and after this
        // tick, but the path just grazes it at an intermediate instant.
        var target=SetTarget(skim,1,start+new V(.005,diameter-.0001));
        skim.Shoot(0,5,default);
        skim.Step();
        Check(skim.Events is [{Kind:ShotEventKind.Contact}] && target.Moving,"Swept grazing shot transfers motion");

        var split=EmptyTable(start);
        double x=Math.Sqrt(diameter*diameter-.030*.030);
        SetTarget(split,1,start+new V(x+.006,.030));
        var earlier=SetTarget(split,2,start+new V(x+.002,-.030));
        split.Shoot(0,5,default);
        split.Step();
        Check(split.Events[0].Other==earlier.Id,"First ball hit follows travel time, independent of ball list order");
        Check(split.FirstBallContact is { } hit && Math.Abs(hit.Cue.X-start.X-.002)<1e-10,"Exact cue contact point");

        var chain=EmptyTable(start);
        var last=SetTarget(chain,1,start+new V(2*diameter+.002,0));
        var middle=SetTarget(chain,2,start+new V(diameter+.001,0));
        chain.Shoot(0,4,default);
        chain.Step();
        Check(chain.Events.Count==2 && chain.Events[0].Other==middle.Id && last.Velocity.X>3 &&
              last.Position.X>start.X+2*diameter+.002,"Remaining step time carries a second impact through a combination");
    }

    private static void CheckCushions()
    {
        var model=new Physics(Mu:.014);
        var rolling=new Ball(0,default){Velocity=new(.5,0),Spin=new(0,.5/Practice.Radius,.001)};
        model.Cloth(rolling,Practice.StepSeconds);
        Check(rolling.Spin.Z==0 && rolling.Velocity.X>0,"Side spin stops without changing sign");

        double Rebound(double y)
        {
            var table=EmptyTable(new(.6,y));
            table.Shoot(-Math.PI/12,1.5,new(.01,0));
            while(table.Active && table.Events.Count==0) table.Step();
            Check(table.Events[0].Kind==ShotEventKind.Cushion && table.Cue.Velocity.Y>0,"Shallow bank rebounds");
            return table.Cue.Velocity.X;
        }
        Check(Math.Abs(Rebound(.100)-Rebound(.101))<.01,"A one-millimetre offset cannot flip cushion grip");

        foreach(var (start,angle,speed) in new[] {
            (new V(.25,.055),Math.PI,.5),
            (new V(1.152,.1),-Math.PI/6,1.2) })
        {
            var table=EmptyTable(start);
            table.Shoot(angle,speed,default);
            while(table.Active)
            {
                var at=table.Cue.Position;
                double step=table.Cue.Velocity.Length*Practice.StepSeconds;
                table.Step();
                Check((table.Cue.Position-at).Length<step+.00001,"A pocket lip cannot teleport the ball");
            }
            Check(!table.TimedOut && table.Events.Any(e=>e.Kind==ShotEventKind.Cushion),"Pocket jaw contact resolves");
        }

        foreach(double speed in new[]{4.85,4.86,4.87})
        {
            var table=EmptyTable(new(.25,.052));
            table.Shoot(Math.PI,speed,default);
            while(table.Active) table.Step();
            Check(table.Cue.Pocketed && table.Events[^1].Other==0,"Adjacent powers cross the same narrow corner throat");
        }
    }

    private static void CheckConditions()
    {
        double Roll(ClothSpeed cloth)
        {
            var table=EmptyTable(new(.50,.40));
            table.ConfigureConditions(cloth,PocketSize.Standard);
            table.Shoot(0,.3,default);
            while(table.Active) table.Step();
            return table.Cue.Position.X;
        }
        double standard=Roll(ClothSpeed.Standard);
        Check(Roll(ClothSpeed.Slow)<standard && standard<Roll(ClothSpeed.Fast),"Cloth speeds change rollout in order");
        bool StraightIn(PocketSize size,double offset)
        {
            var table=new Practice();
            table.ConfigureConditions(ClothSpeed.Standard,size);
            double x=Practice.Width/2+offset;
            Check(table.FirstBoundary(new(x,.15),new(x,-.02),out _,out _,out int pocket),"Side pocket sweep");
            return pocket==1;
        }
        Check(StraightIn(PocketSize.Casual,.034) && !StraightIn(PocketSize.Standard,.034) &&
              StraightIn(PocketSize.Standard,.028) && !StraightIn(PocketSize.Tournament,.028),"Adjustable pocket tips affect actual clearance");
    }

    private static void CheckLayouts()
    {
        var match=new Match(new(Cloth:ClothSpeed.Fast,Pockets:PocketSize.Casual));
        var mirror=new Practice();
        foreach(int seed in new[]{7,11})
        {
            match.Table.Rack(GameKind.EightBall,seed);
            var frame=TableWire.Capture(match,seed);
            mirror.ShowFrame(frame);
            var copy=mirror.CopyLayout();
            Check(copy.Balls.Select(b=>b.Id).SequenceEqual(frame.Balls.Select(b=>b.Id)) &&
                  copy.Cloth==ClothSpeed.Fast && copy.PocketsSetting==PocketSize.Casual,
                  "Rendered and simulated copies preserve host ordering and conditions");
            Check(!copy.EditBall(1,new V(double.NaN,.4)) && !copy.EditBall(1,copy.Cue.Position) &&
                  !copy.EditBall(1,new V(Practice.Width/2,Practice.Radius)) &&
                  !copy.PlaceCue(new V(Practice.Width/2,Practice.Radius)),
                  "Editor and cue placement reject non-finite, occupied and pocket locations");
        }
    }

    private static void CheckBreakAndSideWells()
    {
        foreach(var kind in Enum.GetValues<GameKind>())
        foreach(double angle in new[]{0,.004,-.009,.015})
        {
            var table=new Practice();
            table.Rack(kind,1);
            var starts=table.Balls.Select(b=>b.Position).ToArray();
            var preview=table.CopyLayout();
            Check(table.Shoot(angle,5,default)&&preview.Shoot(angle,5,default)&&
                preview.Cue.Velocity==table.Cue.Velocity,"Break preview matches accepted stroke");
            while(table.Active)table.Step();
            int spread=table.Balls.Where((b,i)=>i>0&&(b.Pocketed||(b.Position-starts[i]).Length>.25)).Count();
            Check(!table.TimedOut && spread>=6,$"{kind} break spread {spread}");
            if(!table.Cue.Pocketed)
                Check(table.Shoot(0,5,default)&&table.Cue.Velocity.Length<=5,"No extra speed after opening stroke");
        }
        foreach(var size in Enum.GetValues<PocketSize>())
        foreach(int pocket in new[]{1,4})
        foreach(double speed in new[]{.35,1.5,5.0})
        {
            double sign=pocket==1?1:-1;
            var center=Practice.Pockets[pocket];
            var t=EmptyTable(center+new V(0,sign*.15));
            t.ConfigureConditions(ClothSpeed.Standard,size);
            Check(t.FirstBoundary(center+new V(-.028,sign*.01),center+new V(.028,sign*.01),
                out _,out _,out int hit)&&hit==pocket,"Crossing the exposed well must drop");
            Check(t.Shoot(-sign*Math.PI/2,speed,default),"Side approach accepted");
            while(t.Active)t.Step();
            Check(t.Cue.Pocketed&&t.Events.Count==1&&t.Events[0].Other==pocket,"Clean side entry without rattling");
        }
    }

    public static void Run()
    {
        CheckBreakAndSideWells();
        CheckEvents();
        CheckCushions();
        CheckConditions();
        CheckLayouts();
        Console.WriteLine("PASS swept contacts, chronological combinations, cushion continuity, pocket jaws and table conditions");
    }
}
