namespace Poolshark.Core;

public static class PokerBot
{
    public static (PokerMove Move,int Target) Choose(PokerView view,ComputerSkill skill,Random rng)
    {
        if(view.Hole is not {Length:2} hole||view.Actor<0)return (PokerMove.Fold,0);
        int a=hole[0]%13,b=hole[1]%13;
        double strength=.12+.36*Math.Max(a,b)/12+.18*Math.Min(a,b)/12+(a==b?.24:0)+(hole[0]/13==hole[1]/13?.07:0);
        if(view.Board.Length>=3)
        {
            int rank=PokerRank.Best(hole.Concat(view.Board).ToArray());
            strength=.22+.10*(rank>>20)+.18*((rank>>16)&15)/14d;
        }
        int active=view.Seats.Count(s=>s is {InHand:true,Folded:false});
        if(skill!=ComputerSkill.Beginner)
        {
            var known=hole.Concat(view.Board).ToHashSet();
            var available=Enumerable.Range(0,52).Where(i=>!known.Contains(i)).ToArray();
            int samples=skill==ComputerSkill.Advanced?70:27; double equity=0;
            for(int trial=0;trial<samples;trial++)
            {
                var copy=available.ToArray();
                int draw=5-view.Board.Length+2*(active-1);
                for(int i=0;i<draw;i++){int j=rng.Next(i,copy.Length);(copy[i],copy[j])=(copy[j],copy[i]);}
                var board=view.Board.Concat(copy.Take(5-view.Board.Length)).ToArray();
                int mine=PokerRank.Best(hole.Concat(board).ToArray()), ties=1;
                int cursor=5-view.Board.Length;
                for(int opponent=1;opponent<active;opponent++)
                {
                    int theirs=PokerRank.Best(board.Append(copy[cursor++]).Append(copy[cursor++]).ToArray());
                    if(theirs>mine){ties=0;break;} if(theirs==mine)ties++;
                }
                if(ties>0)equity+=1d/ties;
            }
            strength=(strength+equity/samples*(skill==ComputerSkill.Advanced?3:1))/(skill==ComputerSkill.Advanced?4:2);
        }
        strength+=(rng.NextDouble()-.5)*(skill==ComputerSkill.Beginner?.25:.12);
        double odds=(double)view.ToCall/Math.Max(1,view.Pot+view.ToCall);
        if(view.MaxRaiseTo>0&&(strength>Math.Max(.39,1d/Math.Max(active,2)+.08)&&rng.NextDouble()<(skill==ComputerSkill.Beginner?.16:.50)||
            skill==ComputerSkill.Advanced&&view.ToCall==0&&active<=3&&rng.NextDouble()<.055))
        {
            int target=Math.Min(view.MaxRaiseTo,view.MinRaiseTo+(skill==ComputerSkill.Advanced?view.Pot/4:0));
            return (PokerMove.RaiseTo,target);
        }
        return view.ToCall==0?(PokerMove.Check,0):strength>=odds+(skill==ComputerSkill.Beginner?.13:.06)?(PokerMove.Call,0):(PokerMove.Fold,0);
    }
}
