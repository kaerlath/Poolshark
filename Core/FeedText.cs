namespace Poolshark.Core;

public static class FeedText
{
    public static string FoulLabel(Foul foul)=>foul switch
    {
        Foul.Scratch=>"scratch",Foul.NoContact=>"no ball contacted",Foul.WrongFirstBall=>"wrong ball hit first",
        Foul.NoRailOrPocket=>"no rail or pocket after contact",Foul.IllegalBreak=>"dry break with fewer than four object balls reaching a rail",_=>"foul"
    };
}
