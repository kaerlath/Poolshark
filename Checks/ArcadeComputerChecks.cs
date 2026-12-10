using Poolshark.Core;
using System.Numerics;

internal static class ArcadeComputerChecks
{
    internal static void Run()
    {
        static void Check(bool ok,string label) { if(!ok) throw new Exception(label); }
        var dartAverages=new List<double>();
        var bowlAverages=new List<double>();
        foreach(var skill in Enum.GetValues<ComputerSkill>())
        {
            var rng=new Random(201);
            dartAverages.Add(Enumerable.Range(0,500).Average(_=>ArcadeOpponents.Darts(skill,501,DartDistance.Regulation,rng).Hit.Points));
            foreach(var distance in Enum.GetValues<DartDistance>())
            {
                var leg=new DartLeg();
                int turns=0;
                while(leg.Winner is null&&turns++<1500)
                {
                    var dart=ArcadeOpponents.Darts(skill,leg.Remaining(leg.Shooter),distance,rng);
                    leg.Throw(dart.Landing);
                }
                Check(leg.Winner is not null,$"{skill} double-out leg at {distance}");
            }
            var rack=new BowlingCard();
            var scores=new List<int>();
            for(int g=0;g<12;g++)
            {
                rack=new();
                while(!rack.Complete)
                {
                    int standing=rack.Standing;
                    var plan=ArcadeOpponents.Bowling(skill,standing,rng);
                    var roll=plan.Release(standing);
                    Check((roll.Fallen&~standing)==0,"Computer cannot score a missing pin");
                    Check(roll.Frames.Length>1,"Computer uses regular animation samples");
                    rack.Roll(roll.Fallen);
                }
                scores.Add(rack.TotalThrough(9)!.Value);
            }
            bowlAverages.Add(scores.Average());
            var spare=ArcadeOpponents.Bowling(skill,1<<9,new Random(81)).Release(1<<9);
            Check(BitOperations.PopCount((uint)spare.Fallen)<=1,"Spare targets only the standing pin");
        }
        Console.WriteLine($"Darts points per throw: {string.Join(", ",dartAverages.Select(n=>n.ToString("0.0")))}.");
        Console.WriteLine($"Bowling score per game: {string.Join(", ",bowlAverages.Select(n=>n.ToString("0.0")))}.");
        Check(dartAverages[0]<dartAverages[1]&&dartAverages[1]<dartAverages[2],"Darts tiers separate");
        Check(bowlAverages[0]<bowlAverages[1]&&bowlAverages[1]<bowlAverages[2],"Bowling tiers separate");
    }
}
