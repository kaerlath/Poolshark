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
    }

    public readonly List<Pair> Pairs=[];
    public int? Champion { get; private set; }
    private readonly int size;
    private readonly Elimination format;
    private readonly int winnersFinal, grandFinal;
    public Bracket(int size,Elimination format)
    {
        if(size is not (4 or 8)||!Enum.IsDefined(format)) throw new ArgumentOutOfRangeException();
        this.size=size; this.format=format;
        Source S(int i)=>new(i,true);
        Source W(int i)=>new(i);
        Source L(int i)=>new(i,Lose:true);
        int Add(string label,Source a,Source b) { Pairs.Add(new(label,a,b)); return Pairs.Count-1; }
        int[] first=new int[size/2];
        for(int i=0;i<first.Length;i++) first[i]=Add($"Winners R1 · {i+1}",S(i*2),S(i*2+1));
        int top=Add(size==4?"Winners final":"Winners semifinal · 1",W(first[0]),W(first[1]));
        int bottom=size==8?Add("Winners semifinal · 2",W(first[2]),W(first[3])):-1;
        winnersFinal=size==8?Add("Winners final",W(top),W(bottom)):top;
        if(format==Elimination.Single) { grandFinal=-1;return; }
        int lower=Add("Losers R1 · 1",L(first[0]),L(first[1]));
        if(size==8)
        {
            int second=Add("Losers R1 · 2",L(first[2]),L(first[3]));
            int cross1=Add("Losers R2 · 1",W(lower),L(bottom));
            int cross2=Add("Losers R2 · 2",W(second),L(top));
            lower=Add("Losers R3",W(cross1),W(cross2));
        }
        int lowerFinal=Add("Losers final",W(lower),L(winnersFinal));
        grandFinal=Add("Grand final",W(winnersFinal),W(lowerFinal));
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
