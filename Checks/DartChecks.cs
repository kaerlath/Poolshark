using Poolshark.Core;

static class DartChecks
{
    static void Expect(bool value,string reason) { if(!value) throw new Exception(reason); }
    static V Point(int index,double radius)=>new(radius*Math.Sin(index*DartBoard.Wedge),-radius*Math.Cos(index*DartBoard.Wedge));
    public static void Run()
    {
        int[] expected=[20,1,18,4,13,6,10,15,2,17,3,19,7,16,8,11,14,9,12,5];
        Expect(DartBoard.Clockwise.SequenceEqual(expected),"traditional clockwise order");
        for(int i=0;i<20;i++)
        {
            Expect(DartBoard.Score(Point(i,.40))==new DartHit(expected[i],DartRing.Single),"single wedge");
            Expect(DartBoard.Score(Point(i,.61))==new DartHit(expected[i],DartRing.Treble),"treble wedge");
            Expect(DartBoard.Score(Point(i,.975))==new DartHit(expected[i],DartRing.Double),"double wedge");
        }
        Expect(DartBoard.Score(default) is {Points:50,IsDouble:true}&&
            DartBoard.Score(new(.06,0)) is {Points:25,IsDouble:false}&&
            DartBoard.Score(new(0,-1.01)).Points==0,"bulls and miss");
        Expect(DartBoard.Score(new(0,-DartBoard.DoubleIn)).Ring==DartRing.Double&&
            DartBoard.Score(new(0,-(DartBoard.DoubleIn-1e-5))).Ring==DartRing.Single,"double wire boundary");
        var leg=new DartLeg();
        var t20=Point(0,.61);
        for(int i=0;i<2;i++) Expect(leg.Throw(t20) is {Result:DartVisitResult.InProgress,Shooter:0},"first two darts retain turn");
        Expect(leg.Throw(t20) is {Result:DartVisitResult.TurnEnded,Remaining:321}&&leg.Shooter==1&&leg.DartsUsed==0,"third dart switches seats");
        foreach(int start in new[]{21,25,59})
        {
            leg.Reset(0,start);
            if(start==25) Expect(leg.Throw(new(.06,0)) is {Result:DartVisitResult.Bust},"outer bull cannot double out");
            else Expect(leg.Throw(start==21?Point(0,.4):t20) is {Result:DartVisitResult.Bust},"leave one or overshoot busts");
            Expect(leg.Remaining(0)==start&&leg.Shooter==1,"bust restores visit start");
        }
        leg.Reset(0,61);
        _=leg.Throw(Point(1,.40));
        Expect(leg.Throw(t20) is {Result:DartVisitResult.Bust,Remaining:61},"bust undoes earlier darts in the same visit");
        leg.Reset(1,50);
        Expect(leg.Throw(default) is {Result:DartVisitResult.Won,Shooter:1}&&leg.Winner==1&&leg.Throw(default) is null,"inner bull is a finishing double");
        leg.Reset(0,40);
        Expect(leg.Throw(Point(0,.97)) is {Result:DartVisitResult.Won,Shooter:0},"double 20 check-out");

        static DartSample[] Track(int fps,double pace,double lateral)
            =>Enumerable.Range(0,fps/4+1).Select(i=>new DartSample((double)i/fps,new(lateral*i/fps,-pace*i/fps))).ToArray();
        static DartThrow Flick(int fps,double forward,double side,DartDistance distance,double sensitivity=1)
        {
            Expect(DartFlick.TryRelease(default,Track(fps,forward,side),distance,sensitivity,123,out var dart),"valid flick");
            return dart;
        }
        var reference=Flick(120,4.4,0,DartDistance.Regulation);
        foreach(int fps in new[]{30,60,90,144,240})
        {
            var sample=Flick(fps,4.4,0,DartDistance.Regulation);
            Expect(Math.Abs(sample.Pace-reference.Pace)<1e-9&&(sample.Landing-reference.Landing).Length<1e-9,
                "same motion produces the same result across sample rates");
        }
        Expect(Flick(60,2.2,0,DartDistance.Regulation,2).Feedback=="Clean release","sensitivity compensates slowly reported motion");
        var soft=Flick(60,2.2,0,DartDistance.Regulation);
        Expect(soft.Feedback=="Soft release"&&soft.Landing.Y>0,"soft releases drop");
        var right=Flick(60,4.4,1.4,DartDistance.Regulation);
        Expect(right.Feedback=="Pulled right"&&right.Landing.X>0,"lateral drift affects landing");
        Expect(Flick(60,2.2,0,DartDistance.Short).Landing.Length<soft.Landing.Length&&
            Flick(60,2.2,0,DartDistance.Long).Landing.Length>soft.Landing.Length,"distance scales error");
        Expect(!DartFlick.TryRelease(default,Track(60,0,0),DartDistance.Regulation,1,4,out _)&&
            !DartFlick.TryRelease(default,Track(60,-5,0),DartDistance.Regulation,1,4,out _),"taps and backswings cancel");
        Console.WriteLine("PASS traditional dartboard zones, 501 visit/bust/double-out, mouse-rate parity, sensitivity, drift and distance");
    }
}
