using Poolshark.Core;

// Sources are seeds or the resolved winner/loser of an earlier match.
internal sealed class Bracket
{
    internal readonly record struct Source(int Index,bool Seed=false,bool Lose=false);
    internal sealed class Pair(string label,Source left,Source right)
    {
        public readonly string Label=label;
        public readonly Source Left=left,Right=right;
        public int? Winner,Loser;
        public string? Code;
        public Room? Room;
        public GuestTicket[]? Tickets;
        public DateTimeOffset? CompletedAt;
    }

    public readonly List<Pair> Pairs=[];
    public int? Champion { get; private set; }
    private readonly int size;
    private readonly Elimination format;
    private readonly int winnersFinal, grandFinal;
    public Bracket(int size,Elimination format)
    {
        if(size is not (4 or 8 or 16)||!Enum.IsDefined(format)) throw new ArgumentOutOfRangeException();
        this.size=size; this.format=format;
        Source S(int i)=>new(i,true);
        Source W(int i)=>new(i);
        Source L(int i)=>new(i,Lose:true);
        int Add(string label,Source a,Source b) { Pairs.Add(new(label,a,b)); return Pairs.Count-1; }
        var winners=new List<int[]>();
        winners.Add(Enumerable.Range(0,size/2).Select(i=>Add($"Winners R1 · {i+1}",S(i*2),S(i*2+1))).ToArray());
        while(winners[^1].Length>1)
        {
            var previous=winners[^1];
            int round=winners.Count+1;
            winners.Add(Enumerable.Range(0,previous.Length/2).Select(i=>
                Add(previous.Length==2?"Winners final":$"Winners R{round} · {i+1}",W(previous[i*2]),W(previous[i*2+1]))).ToArray());
        }
        winnersFinal=winners[^1][0];
        if(format==Elimination.Single) { grandFinal=-1;return; }
        var first=winners[0];
        var lower=Enumerable.Range(0,first.Length/2).Select(i=>Add($"Losers R1 · {i+1}",L(first[i*2]),L(first[i*2+1]))).ToArray();
        int lowerRound=2;
        for(int round=1;round<winners.Count;round++)
        {
            var previous=lower;
            var drops=winners[round];
            bool final=round==winners.Count-1;
            lower=Enumerable.Range(0,drops.Length).Select(i=>
                Add(final?"Losers final":$"Losers R{lowerRound} · {i+1}",W(previous[i]),L(drops.Length>1?drops[i^1]:drops[i]))).ToArray();
            lowerRound++;
            if(final) break;
            previous=lower;
            lower=Enumerable.Range(0,previous.Length/2).Select(i=>
                Add($"Losers R{lowerRound} · {i+1}",W(previous[i*2]),W(previous[i*2+1]))).ToArray();
            lowerRound++;
        }
        grandFinal=Add("Grand final",W(winnersFinal),W(lower[0]));
    }
    public int? Player(Source source)=>source.Seed?source.Index:source.Lose?Pairs[source.Index].Loser:Pairs[source.Index].Winner;
    public bool Resolve(int index,int seat)
    {
        if(Champion is not null||index<0||index>=Pairs.Count||seat is not (0 or 1)) return false;
        var pair=Pairs[index];
        if(pair.Winner is not null||Player(pair.Left) is not int a||Player(pair.Right) is not int b||a==b||a>=size||b>=size) return false;
        (pair.Winner,pair.Loser)=seat==0?(a,b):(b,a);
        if(format==Elimination.Single&&index==winnersFinal||grandFinal>=0&&index>grandFinal)
            Champion=pair.Winner;
        else if(index==grandFinal)
        {
            if(seat==0) Champion=a;
            else Pairs.Add(new("Grand final reset",pair.Left,pair.Right));
        }
        return true;
    }
}
