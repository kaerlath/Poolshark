namespace Poolshark.Core;

public sealed record DominionAction(int From,int To,int Edge,bool Break=false);
public sealed record DominionView(int[] Pieces,int[] Walls,int[] Territory,int[] Largest,int[] Breaks,int[] Remaining,
    bool Placing,DominionAction[] Legal,int? ActionMs)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public long ReceivedAt {get;init;}
}

public sealed partial class BoardGame
{
    public const string DominionTitle="Crystal Dominion";
    public const int DominionSize=7;
    // Edges 0–41 join horizontal neighbors; edges 42–83 join vertical neighbors.
    public static (int A,int B) DominionEdge(int edge)
    {
        if(edge<42)return (edge/6*7+edge%6,edge/6*7+edge%6+1);
        int a=edge-42;
        return (a,a+7);
    }

    private static readonly (int To,int Edge)[][] DominionNeighbors=Enumerable.Range(0,49).Select(cell=>
        Enumerable.Range(0,84).Select(edge=>(Edge:edge,Ends:DominionEdge(edge)))
        .Where(x=>x.Ends.A==cell||x.Ends.B==cell).Select(x=>(x.Ends.A==cell?x.Ends.B:x.Ends.A,x.Edge)).ToArray()).ToArray();

    private int[] dominionPieces=[],dominionWalls=[],dominionTerritory=[],dominionLargest=[],dominionBreaks=[],dominionRemaining=[];
    private readonly Queue<int> dominionSetup=new();
    private bool dominionPlacing=true;
    private long dominionDeadline;

    private void InitializeDominion()
    {
        dominionPieces=Enumerable.Repeat(-1,49).ToArray();
        dominionWalls=Enumerable.Repeat(-1,84).ToArray();
        dominionTerritory=Enumerable.Repeat(-1,49).ToArray();
        dominionLargest=new int[seats];
        dominionBreaks=Enumerable.Repeat(seats>2?1:0,seats).ToArray();
        dominionRemaining=Enumerable.Repeat(2,seats).ToArray();
        if(seats==2)
        {
            dominionPieces[8]=dominionPieces[40]=0;
            dominionPieces[12]=dominionPieces[36]=1;
        }
        foreach(int player in Enumerable.Range(0,seats))dominionSetup.Enqueue(player);
        foreach(int player in Enumerable.Range(0,seats).Reverse())dominionSetup.Enqueue(player);
        NextDominionPlacement();
    }

    public void ResetDominionTimer()=>dominionDeadline=Environment.TickCount64+90000;

    private void NextDominionPlacement()
    {
        while(dominionSetup.TryDequeue(out int seat))
        {
            if(!Active(seat))continue;
            turn=seat;message=$"Seat {seat+1} places a piece.";ResetDominionTimer();return;
        }
        dominionPlacing=false;
        UpdateDominionTerritory();
        turn=Enumerable.Range(0,seats).First(Active);
        if(!FinishDominionIfNeeded()&&!DominionActions(turn).Any())AdvanceDominion();
        message="Place a wall after moving a piece.";
        ResetDominionTimer();
    }

    private static IEnumerable<int> DominionDestinations(int from,int[] pieces,int[] walls)
    {
        var visited=new HashSet<int>{from};
        var frontier=new Queue<(int Cell,int Distance)>();
        frontier.Enqueue((from,0));
        while(frontier.TryDequeue(out var state))
        {
            yield return state.Cell;
            if(state.Distance==2)continue;
            foreach(var (to,edge) in DominionNeighbors[state.Cell])
                if(walls[edge]<0&&pieces[to]<0&&visited.Add(to))frontier.Enqueue((to,state.Distance+1));
        }
    }

    private IEnumerable<DominionAction> DominionActions(int seat)
    {
        if(!Active(seat))yield break;
        if(dominionPlacing)
        {
            for(int i=0;i<49;i++)if(dominionPieces[i]<0)yield return new(-1,i,-1);
            yield break;
        }
        for(int from=0;from<49;from++)
        {
            if(dominionPieces[from]!=seat)continue;
            foreach(int to in DominionDestinations(from,dominionPieces,dominionWalls))
                foreach(var (_,edge) in DominionNeighbors[to])
                    if(dominionWalls[edge]<0)yield return new(from,to,edge);
                    else if(dominionBreaks[seat]>0)yield return new(from,to,edge,true);
        }
    }

    private (int[] Territory,int[] Totals,int[] Largest,bool AllSeparated) AnalyzeDominion(int[] pieces,int[] walls)
    {
        int[] owner=Enumerable.Repeat(-1,49).ToArray(),totals=new int[seats],largest=new int[seats];
        bool[] visited=new bool[49];
        bool separated=true;
        for(int start=0;start<49;start++)
        {
            if(visited[start])continue;
            var region=new List<int>{start};
            var owners=new HashSet<int>();
            visited[start]=true;
            for(int index=0;index<region.Count;index++)
            {
                int cell=region[index];
                if(pieces[cell]>=0)owners.Add(pieces[cell]);
                foreach(var (to,edge) in DominionNeighbors[cell])
                    if(!visited[to]&&walls[edge]<0){visited[to]=true;region.Add(to);}
            }
            if(owners.Count>1){separated=false;continue;}
            if(owners.Count==0)continue;
            int seat=owners.Single();
            totals[seat]+=region.Count;
            largest[seat]=Math.Max(largest[seat],region.Count);
            foreach(int cell in region)owner[cell]=seat;
        }
        return (owner,totals,largest,separated);
    }

    private bool UpdateDominionTerritory()
    {
        if(dominionPlacing)return false;
        var result=AnalyzeDominion(dominionPieces,dominionWalls);
        dominionTerritory=result.Territory;
        dominionLargest=result.Largest;
        Array.Copy(result.Totals,scores,seats);
        return result.AllSeparated;
    }

    private bool FinishDominionIfNeeded()
    {
        bool separated=UpdateDominionTerritory();
        if(Enumerable.Range(0,seats).Count(Active)>1&&!separated)return false;
        finished=true;message="Dominion is decided.";return true;
    }

    private int[] DominionWinners(int[] eligible)
    {
        if(eligible.Length==0)return [];
        int best=eligible.Max(i=>scores[i]);
        int largest=eligible.Where(i=>scores[i]==best).Max(i=>dominionLargest[i]);
        return eligible.Where(i=>scores[i]==best&&dominionLargest[i]==largest).ToArray();
    }

    private void AdvanceDominion()
    {
        for(int i=0;i<seats;i++)
        {
            AdvanceTurn();
            if(DominionActions(turn).Any()){ResetDominionTimer();return;}
        }
        finished=true;message="No legal wall actions remain.";
    }

    private bool ApplyDominion(int seat,BoardMove move,out string error)
    {
        error="Choose a legal Crystal Dominion move.";
        if(finished||!Active(seat))return false;
        if(move.Kind=="concede")
        {
            conceded[seat]=true;
            for(int i=0;i<49;i++)if(dominionPieces[i]==seat)dominionPieces[i]=-1;
            if(Enumerable.Range(0,seats).Count(Active)<=1){dominionPlacing=false;FinishDominionIfNeeded();return true;}
            if(dominionPlacing){if(turn==seat)NextDominionPlacement();}
            else if(!FinishDominionIfNeeded()&&turn==seat)AdvanceDominion();
            message=$"Seat {seat+1} conceded.";return true;
        }
        if(seat!=turn)return false;
        if(dominionPlacing)
        {
            if(move.Kind!="dominion-place"||move.Value<0||move.Value>=49||dominionPieces[move.Value]>=0)return false;
            dominionPieces[move.Value]=seat;
            dominionRemaining[seat]--;
            NextDominionPlacement();return true;
        }
        if(move.Kind!="dominion-turn"||move.Choices is not {Length:3} choice||move.Value is <0 or >1)return false;
        var action=new DominionAction(choice[0],choice[1],choice[2],move.Value==1);
        if(!DominionActions(seat).Contains(action))return false;
        dominionPieces[action.From]=-1;
        dominionPieces[action.To]=seat;
        dominionWalls[action.Edge]=action.Break?-1:seat;
        if(action.Break)dominionBreaks[seat]--;
        message=$"Seat {seat+1} {(action.Break?"broke":"built")} a wall.";
        if(!FinishDominionIfNeeded())AdvanceDominion();
        return true;
    }

    private DominionView DominionSnapshot()=>new([..dominionPieces],[..dominionWalls],[..dominionTerritory],[..dominionLargest],
        [..dominionBreaks],[..dominionRemaining],dominionPlacing,finished?[]:DominionActions(turn).ToArray(),
        finished?null:(int)Math.Clamp(dominionDeadline-Environment.TickCount64,0,90000));

    public bool TickDominionTimer()
    {
        if(kind!=BoardGameKind.Dominion||finished||Environment.TickCount64<dominionDeadline)return false;
        return Apply(turn,ChooseDominionMove(ComputerSkill.Beginner,Random.Shared),out _);
    }

    private static BoardMove DominionMove(DominionAction a)=>a.From<0?new("dominion-place",a.To):
        new("dominion-turn",a.Break?1:0,Choices:[a.From,a.To,a.Edge]);

    private BoardMove ChooseDominionMove(ComputerSkill skill,Random random)
    {
        var legal=DominionActions(turn).ToArray();
        if(skill==ComputerSkill.Beginner)return DominionMove(legal[random.Next(legal.Length)]);
        if(dominionPlacing)
        {
            double Opening(DominionAction a)
            {
                int x=a.To%7,y=a.To/7;
                int nearest=Enumerable.Range(0,49).Where(i=>dominionPieces[i]==turn)
                    .Select(i=>Math.Abs(i%7-x)+Math.Abs(i/7-y)).DefaultIfEmpty(4).Min();
                return -(Math.Abs(x-3)+Math.Abs(y-3))*.6+Math.Min(nearest,4)*.4+random.NextDouble();
            }
            return DominionMove(legal.MaxBy(Opening)!);
        }
        double Evaluate(DominionAction a)
        {
            var pieces=(int[])dominionPieces.Clone();
            var walls=(int[])dominionWalls.Clone();
            pieces[a.From]=-1;pieces[a.To]=turn;walls[a.Edge]=a.Break?-1:turn;
            var area=AnalyzeDominion(pieces,walls);
            double score=(area.Totals[turn]-Enumerable.Range(0,seats).Where(i=>i!=turn&&Active(i)).Select(i=>area.Totals[i]).DefaultIfEmpty().Max())*3;
            if(area.AllSeparated)score+=score>=0?20:-20;
            if(skill==ComputerSkill.Advanced)
            {
                // A protected cell is valuable, but preserve future mobility in contested areas.
                int Mobility(int seat)=>Enumerable.Range(0,49).Where(i=>pieces[i]==seat)
                    .SelectMany(i=>DominionDestinations(i,pieces,walls)).Distinct().Count();
                score+=Mobility(turn)*.65-Enumerable.Range(0,seats).Where(i=>i!=turn&&Active(i)).Select(Mobility).DefaultIfEmpty().Max()*.6;
                score+=area.Largest[turn]*.2;
            }
            return score-(a.Break?1.5:0)+random.NextDouble()*(skill==ComputerSkill.Advanced?.4:2);
        }
        return DominionMove(legal.MaxBy(Evaluate)!);
    }
}
