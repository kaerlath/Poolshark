namespace Poolshark.Core;

public readonly record struct ComputerBowl(float Board,float Target,float Hook,float Power,BallType Ball=BallType.Reactive,LaneOil Oil=LaneOil.House,string? Wear=null,float Spin=1,BowlSkin Skin=BowlSkin.Sapphire)
{
    public BowlingRoll Release(int standing)=>BowlingLane.Throw(Board,Target,Hook,Power,standing,Ball,Oil,Wear is {Length:26}?Convert.FromHexString(Wear):null,Spin);
}

public static class ArcadeOpponents
{
    // Center-biased, bounded noise without promising a hit or a strike.
    private static double Error(Random random)=>(random.NextDouble()+random.NextDouble()-1);
    private static V DartTarget(int number,double radius)
    {
        if(number==25) return new(0,0);
        int wedge=0;
        while(DartBoard.Clockwise[wedge]!=number) wedge++;
        return new(Math.Sin(wedge*DartBoard.Wedge)*radius,-Math.Cos(wedge*DartBoard.Wedge)*radius);
    }

    public static DartThrow Darts(ComputerSkill skill,int remaining,DartDistance distance,Random random)
    {
        int preferred=skill==ComputerSkill.Advanced?16:20;
        double radius=skill==ComputerSkill.Beginner?.77:(DartBoard.TrebleIn+DartBoard.TrebleOut)/2;
        int number=20;
        if(remaining<=40&&remaining%2==0)
        { number=remaining/2; radius=(DartBoard.DoubleIn+DartBoard.DoubleOut)/2; }
        else if(remaining==50&&skill!=ComputerSkill.Beginner)
        { number=25; radius=0; }
        else if(remaining<=61)
        {
            // Prefer a high-percentage single that leaves a double, rather than
            // aiming at T20 and repeatedly busting small remainders.
            number=Enumerable.Range(1,20)
                .Where(n=>remaining-n is >=2 and <=40 && (remaining-n)%2==0)
                .OrderBy(n=>Math.Abs((remaining-n)/2-preferred)).FirstOrDefault();
            if(number!=0) radius=.78;
            else if(remaining>41) { number=20; radius=.78; }
            else number=1;
        }
        V aim=DartTarget(number,radius);
        double accuracy=skill switch { ComputerSkill.Beginner=>.205,ComputerSkill.Intermediate=>.09,_=>.041 };
        accuracy*=DartFlick.Metres(distance)/DartFlick.Metres(DartDistance.Regulation);
        // Double-ring radial error causes misses to fall either in the single
        // bed or outside the wire, just as with a human throw.
        aim+=new V(Error(random)*accuracy,Error(random)*accuracy);
        double seconds=.09;
        double pace=DartFlick.IdealPace+Error(random)*accuracy*8;
        var input=new DartInput(aim,pace*seconds,Error(random)*accuracy*.16,seconds,1);
        if(!DartFlick.TryThrow(input,distance,(ulong)random.NextInt64(),out var dart))
            throw new InvalidOperationException("Computer dart shot was invalid.");
        return dart;
    }

    public static ComputerBowl PlanLane(int tier,int standing,Random random,LaneOil oil,byte[] wear,int precision=0)
    {
        var shot=Bowling((ComputerSkill)Math.Min(tier,2),precision==0?standing:precision,random)
            with {Oil=oil,Wear=Convert.ToHexString(wear),Skin=BowlSkin.Ruby};
        if(tier<3)return shot;
        // Compare routes on a copy of the lane. Candidate rolls never change lane wear.
        const int tries=3;
        int best=int.MinValue;
        var choice=shot;
        for(int i=0;i<tries;i++){
            float shift=i==0?0:(i%2==0?-1:1)*((i+1)/2)*.0035f;
            var candidate=shot with {Target=Math.Clamp(shot.Target+shift,-.49f,.49f)};
            int hit=candidate.Release(standing).Fallen;
            int value=precision==0?System.Numerics.BitOperations.PopCount((uint)hit):
                10*System.Numerics.BitOperations.PopCount((uint)(hit&precision))-2*System.Numerics.BitOperations.PopCount((uint)(hit&~precision));
            if(value>best){choice=candidate;best=value;}
            if(hit==(precision==0?standing:precision))break;
        }
        return choice with {Target=Math.Clamp(choice.Target+(float)Error(random)*.0018f,-.49f,.49f)};
    }
    public static ComputerBowl Bowling(ComputerSkill skill,int standing,Random random)
    {
        bool full=standing==BowlingCard.FullRack;
        bool advanced=skill==ComputerSkill.Advanced;
        float noise=skill switch { ComputerSkill.Beginner=>.50f,ComputerSkill.Intermediate=>.235f,_=>.047f };
        float board=0,hook=0;
        float power=Math.Clamp((advanced?.87f:skill==ComputerSkill.Beginner?.57f:.72f)+(float)Error(random)*noise,0,1);
        float impact=0;
        float y=BowlingLane.Deck;
        if(full)
        {
            if(skill!=ComputerSkill.Beginner) impact=.075f;
            if(advanced) { board=.29f; hook=-.43f; }
        }
        else
        {
            var pins=Enumerable.Range(0,10).Where(i=>(standing&(1<<i))!=0).ToArray();
            if(pins.Length!=0)
            {
                int pin=pins.OrderByDescending(i=>advanced?pins.Count(j=>Math.Abs(BowlingLane.Pin(i).X-BowlingLane.Pin(j).X)<.18f):0)
                    .ThenBy(i=>i).First();
                var spot=BowlingLane.Pin(pin);
                impact=spot.X; y=spot.Y;
                board=Math.Clamp(-spot.X*.64f,-.38f,.38f);
            }
        }
        float speed=4.5f+power*4.2f;
        float hookTravel=hook*.95f*MathF.Pow(Math.Max(0,y-11.5f)/speed,2)*.5f;
        impact+=(float)Error(random)*noise;
        float target=Math.Clamp(board+(impact-board-hookTravel)*BowlingLane.Arrows/y,-.49f,.49f);
        return new(board,target,hook,power);
    }
}


