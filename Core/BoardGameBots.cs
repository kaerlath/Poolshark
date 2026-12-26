namespace Poolshark.Core;

public sealed partial class BoardGame
{
    public BoardMove ChooseBotMove(ComputerSkill skill,Random random)
    {
        if(finished)throw new InvalidOperationException("The game is over.");
        if(IsCardGame(kind))return CardBot(skill,random);
        return kind switch
        {
            BoardGameKind.Dominion=>ChooseDominionMove(skill,random),
            BoardGameKind.Quips=>ChooseQuipMove(skill,random,ActionSeat),
            BoardGameKind.FiveDice=>ChooseDiceMove(skill,random),
            BoardGameKind.CrosswordTiles=>ChooseWordMove(skill),
            BoardGameKind.Mystery=>ChooseMysteryMove(skill,random),
            BoardGameKind.Guild=>ChooseGuildMove(skill),
            BoardGameKind.Skyline=>ChooseSkylineMove(skill,random),
            BoardGameKind.BrightTrial=>ChooseBrightTrialMove(skill,random),
            _ when IsNewClassic(kind)=>ChooseClassicBot(skill,random),
            _=>ChooseColorMove(skill,random)
        };
    }

    private BoardMove ChooseDiceMove(ComputerSkill skill,Random random)
    {
        if(rolls==0)return new("roll");
        var available=Enumerable.Range(0,DiceCategories.Count).Where(i=>!cards[turn][i].HasValue).ToArray();
        double Utility(int[] faces,int category)
        {
            int points=DiceScore(faces,category);
            double upper=category<6&&points>0&&skill!=ComputerSkill.Beginner?points*.21:0;
            return points+upper-(points==0&&category is 11 or 12?4:0);
        }
        int best=available.MaxBy(i=>Utility(dice,i));
        if(rolls>=3||DiceScore(dice,best)>=30)return new("score",best);
        var groups=dice.GroupBy(x=>x).OrderByDescending(g=>g.Count()).ThenByDescending(g=>g.Key);
        int face=groups.First().Key;
        int hold=0;
        for(int i=0;i<5;i++)if(dice[i]==face)hold|=1<<i;
        if(skill==ComputerSkill.Beginner)return new("roll",hold);
        int samples=skill==ComputerSkill.Advanced?72:21;
        double bestAverage=double.MinValue;
        var sample=new int[5];
        for(int mask=0;mask<31;mask++)
        {
            double total=0;
            for(int trial=0;trial<samples;trial++)
            {
                for(int i=0;i<5;i++)sample[i]=(mask&(1<<i))!=0?dice[i]:random.Next(1,7);
                total+=available.Max(category=>Utility(sample,category));
            }
            if(total>bestAverage){bestAverage=total;hold=mask;}
        }
        return new("roll",hold);
    }

    private BoardMove ChooseColorMove(ComputerSkill skill,Random random)
    {
        var hand=colorHands[turn];
        var playable=hand.Where(ColorLegal).ToArray();
        if(playable.Length==0)return new(drawnCard<0?"draw":"pass");
        var card=skill==ComputerSkill.Beginner?playable[random.Next(playable.Length)]:
            playable.MaxBy(c=>(c.Wild?-3:hand.Count(x=>x.Color==c.Color))+
                (c.Kind==ColorCardKind.Number?0:skill==ComputerSkill.Advanced?4:1));
        int color=skill==ComputerSkill.Beginner?random.Next(4):
            Enumerable.Range(0,4).MaxBy(c=>hand.Count(x=>x.Color==c));
        return new("play",card!.Id,Color:color,LastCall:hand.Count!=2||skill!=ComputerSkill.Beginner||random.Next(5)!=0);
    }

    private BoardMove ChooseWordMove(ComputerSkill skill)
    {
        var rack=racks[turn];
        bool opening=grid.All(c=>c=='.');
        int candidates=0;
        int budget=skill switch {ComputerSkill.Beginner=>160,ComputerSkill.Intermediate=>950,_=>2800};
        var anchors=opening?[84]:Enumerable.Range(0,grid.Length).Where(p=>grid[p]!='.').ToArray();
        var byLetter=anchors.GroupBy(p=>grid[p]).ToDictionary(group=>group.Key,group=>group.ToArray());
        BoardMove? best=null;int bestPoints=-1;
        foreach(var word in Lexicon.Value)
        {
            if(word.Length<2||word.Length>Math.Min(opening?7:9,rack.Count+(opening?0:2)))continue;
            string letters=word.ToUpperInvariant();
            int spare=0, used=0;
            foreach(char letter in letters)
                if(!FindRack(letter,rack,ref used,out _))spare++;
            if(spare>(opening?0:2))continue;
            for(int offset=0;offset<letters.Length;offset++)
            {
                if(!byLetter.TryGetValue(opening?'.':letters[offset],out var locations))continue;
                foreach(int anchor in locations)foreach(int stride in new[]{1,GridSize})
                {
                    int start=anchor-offset*stride,end=start+(letters.Length-1)*stride;
                    if(start<0||end>=grid.Length||stride==1&&start/GridSize!=end/GridSize)continue;
                    var tiles=new List<LetterPlacement>();
                    int usedRack=0;
                    for(int j=0;j<letters.Length;j++)
                    {
                        int pos=start+j*stride;
                        if(grid[pos]==letters[j])continue;
                        if(grid[pos]!='.'||!FindRack(letters[j],rack,ref usedRack,out int index)){tiles.Clear();break;}
                        tiles.Add(new(pos,index,letters[j]));
                    }
                    if(tiles.Count==0)continue;
                    candidates++;
                    var move=new BoardMove("place",Tiles:[..tiles]);
                    int points=0;
                    if(ApplyTiles(move,out _,preview:true,onScore:value=>points=value)&&points>bestPoints)
                    {
                        best=move;bestPoints=points;
                        if(skill==ComputerSkill.Beginner)return best;
                    }
                    if(candidates>=budget)return best??FallbackWordMove(rack);
                }
            }
        }
        return best??FallbackWordMove(rack);
    }

    private BoardMove FallbackWordMove(List<char> rack)
    {
        if(bag.Count<7||rack.Count==0)return new("pass");
        int mask=0;
        foreach(int i in Enumerable.Range(0,rack.Count).Where(i=>rack[i]!='?').OrderByDescending(i=>LetterValue(rack[i])).Take(3))
            mask|=1<<i;
        return mask==0?new("pass"):new("exchange",mask);
    }

    private static bool FindRack(char letter,List<char> rack,ref int used,out int index)
    {
        for(int pass=0;pass<2;pass++)for(int i=0;i<rack.Count;i++)
            if((used&(1<<i))==0&&rack[i]==(pass==0?letter:'?'))
            {
                used|=1<<i;index=i;return true;
            }
        index=-1;return false;
    }
}


