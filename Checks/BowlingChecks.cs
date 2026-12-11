using System.Numerics;
using Poolshark.Core;
internal static class BowlingChecks
{
    internal static void Run()
    {
        static void Check(bool x,string name) { if(!x) throw new Exception(name); }
        var c=new BowlingCard();
        for(int i=0;i<12;i++) c.Roll(1023);
        Check(c.Complete&&c.TotalThrough(9)==300,"Perfect");
        c=new();
        for(int i=0;i<10;i++) { c.Roll(31); c.Roll(992); }
        Check(c.Standing==1023,"Spare fill full");
        c.Roll(31); Check(c.TotalThrough(9)==150,"All spares");
        c=new();
        for(int i=0;i<18;i++) c.Roll(0);
        c.Roll(1023); c.Roll(127);
        Check(c.Standing==896,"Tenth strike then seven retains three pins");
        c.Roll(896); Check(c.TotalThrough(9)==20,"Tenth X7/");
        c=new(); c.Roll(31);
        Check(c.TotalThrough(0)==null&&c.Standing==992,"Incomplete with pin leave");
        try { c.Roll(1); throw new Exception("Already fallen pin accepted"); } catch(ArgumentException) { }
        var gutter=BowlingLane.Throw(.49f,.49f,1,.4f,1023);
        Check(gutter.Fallen==0&&gutter.Frames.Any(p=>p.Ball.X>.53f),"Gutter");
        var curved=BowlingLane.Throw(0,0,.32f,.7f,0);
        Check(curved.Frames.Where(p=>p.Ball.Y<8).All(p=>p.Ball.X==0)&&curved.Frames.Any(p=>p.Ball.Y>14&&p.Ball.X>.02f),"Late hook");
        var rng=new Random(51);float previous=.5f;
        for(int i=0;i<1000;i++)
        {
            float center=BowlingRelease.NextCenter(previous,rng);
            Check(center>=.30f&&center<=.70f&&Math.Abs(center-previous)>.054f,"Bounded green-zone movement");
            Check(BowlingRelease.Resolve(.16f,center,center)==BowlingRelease.Resolve(.16f,center,center,true)&&
                BowlingRelease.Resolve(.16f,center,center).Target==.16f,"Clean release preserves aim on both passes");
            Check(BowlingRelease.Resolve(0,center-.1f,center).Target<0&&
                BowlingRelease.Resolve(0,center+.1f,center,true).Target<0,"Reverse pass keeps early/late timing meaningful");
            previous=center;
        }
        Check(BowlingRelease.Sweep(.39) is {Marker:.5f,Reverse:false}&&
              BowlingRelease.Sweep(1.17) is {Marker:.5f,Reverse:true}&&
              BowlingRelease.Sweep(1.56).Marker==0,"Continuous outward and return sweep");
        var good=BowlingRelease.Resolve(0,.5f);
        var early=BowlingRelease.Resolve(0,0);
        var late=BowlingRelease.Resolve(0,1);
        Check(good.Target==0&&BowlingRelease.Resolve(0,.53f)==good,"Clean timing window holds aim");
        Check(early.Target<-.13f&&late.Target>.13f,"Missed timing has directional consequence");
        var earlyShot=BowlingLane.Throw(0,early.Target,0,.98f,1023);
        var lateShot=BowlingLane.Throw(0,late.Target,0,.98f,1023);
        Check(earlyShot.Fallen!=1023&&lateShot.Fallen!=1023,"High power does not erase missed timing");
        var straight=BowlingLane.Throw(0,0,0,.7f,1023);
        Check(straight.Fallen!=0,"Headpin collision");
        Check(straight.Frames.Any(p=>Vector2.DistanceSquared(p.Pins[1],BowlingLane.Pin(1))>.01f),"Pin motion");
        var pocketShots=Enumerable.Range(-12,25).Select(i=>BowlingLane.Throw(0,i*.004f,0,.9f,1023)).ToArray();
        Check(pocketShots.Any(r=>r.Fallen==1023),"Pocket can strike");
        var spare=BowlingLane.Throw(0,0,0,.7f,1);
        Check(spare.Fallen==1,"Single headpin spare");
        Check(straight.Frames.SequenceEqual(BowlingLane.Throw(0,0,0,.7f,1023).Frames,new PoseComparer()),"Determinism");
        Console.WriteLine("Bowling score, pin leaves, gutters, strike, spare and deterministic replay checks passed.");
    }
    private sealed class PoseComparer : IEqualityComparer<BowlingPose>
    {
        public bool Equals(BowlingPose a,BowlingPose b)=>a.Ball==b.Ball&&a.Speed==b.Speed&&a.Pins.SequenceEqual(b.Pins);
        public int GetHashCode(BowlingPose p)=>p.Ball.GetHashCode();
    }
}



