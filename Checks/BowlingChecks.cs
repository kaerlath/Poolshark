using System.Numerics;
using Poolshark.Core;
internal static class BowlingChecks
{
    internal static void Run()
    {
        static void Check(bool x,string name) { if(!x) throw new Exception(name); }
        Check(BowlingMatch.MarksFor([0,10])=="–/"&&BowlingMatch.MarksFor([10,0,10])=="X–/"&&BowlingMatch.MarksFor([10,10,10])=="XXX","Fresh rack marks");
        var baker=new BowlingMatch(BowlingFormat.Teams2,mode:BowlMode.Baker);
        for(int i=0;i<18;i++){Check(baker.Shooter==i%4,"Baker rotation");baker.Roll(1023);}
        for(int i=0;i<6;i++){Check(baker.Shooter==2+i/3,"Baker tenth fills");baker.Roll(1023);}
        Check(baker.Complete&&baker.Scores.SequenceEqual(new[]{300,300}),"Baker shared totals");
        var tap=new BowlingMatch(BowlingFormat.Singles2,mode:BowlMode.NoTap,solo:true);
        for(int i=0;i<12;i++)tap.Roll(511);
        Check(tap.Scores[0]==300,"No tap perfect");
        tap=new(BowlingFormat.Singles2,mode:BowlMode.NoTap,solo:true);
        tap.Roll(0);tap.Roll(511);
        Check(tap.Scores[0]==9,"No tap does not promote the second ball");
        var elimination=new BowlingMatch(BowlingFormat.Singles4,mode:BowlMode.Elimination);
        for(int i=0;i<4;i++)elimination.Roll(0);
        Check(elimination.Snapshot(null).Eliminated==0,"Elimination ties");
        for(int n=0;n<9;n++)elimination.Roll((1<<elimination.Shooter)-1);
        Check(elimination.Complete&&elimination.Winner==3,"Elimination survivor");
        var drills=new BowlingMatch(BowlingFormat.Singles2,mode:BowlMode.Drills,solo:true){DrillMask=576};
        drills.Roll(64);Check(drills.Standing==576&&!drills.Complete,"Repeat leave");
        foreach(var m in Enum.GetValues<BowlMode>())foreach(var f in Enum.GetValues<BowlingFormat>()){
            if(!BowlingMatch.Supports(m,f))continue;
            var match=new BowlingMatch(f,1,m);
            for(int i=0;i<200&&!match.Complete;i++)match.Roll(m==BowlMode.Precision?match.TargetMask:match.Standing);
            Check(match.Complete,"Format completion "+m+" "+f);
            if(m==BowlMode.SpareChallenge)Check(match.Scores.All(x=>x==100*(BowlingMatch.Teams(f)?BowlingMatch.Seats(f)/2:1)),"Spare challenge");
            if(m==BowlMode.Precision)Check(match.Scores.All(x=>x==120*(BowlingMatch.Teams(f)?BowlingMatch.Seats(f)/2:1)),"Precision");
        }
        var lane=new BowlingMatch(BowlingFormat.Singles2);
        var testShot=BowlingLane.Throw(0,0,.25f,.85f,1023);
        lane.Track(testShot);
        Check(lane.Wear.Sum(x=>(int)x)>0&&BowlingLane.Grip(new(0,11),LaneOil.House,lane.Wear)>BowlingLane.Grip(new(0,11),LaneOil.House,null),"Oil changes along play");
        foreach(var oil in Enum.GetValues<LaneOil>())foreach(var type in Enum.GetValues<BallType>()){
            var shot=BowlingLane.Throw(.1f,.085f,-.3f,.85f,1023,type,oil,lane.Wear);
            Check(shot.Frames.All(x=>float.IsFinite(x.Rotation)&&x.Lean!.All(v=>float.IsFinite(v.X+v.Y))),"Stable spin and tilt");
            for(int i=0;i<10;i++)if((shot.Fallen&(1<<i))!=0)Check(shot.Frames[^1].Lean![i].Length()>.95f||shot.Frames[^1].Pins[i].Y>=BowlingLane.End,"Fallen pin stays down");
        }
        Check(!new BowlingInput(0,0,0,.5f,.5f,Spin:float.NaN).Valid,"Invalid spin");
        Console.WriteLine("PASS lane modes, Baker, marks, wear and persistent pinfall");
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



