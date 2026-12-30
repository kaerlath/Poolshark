using System.Security.Cryptography;

namespace Poolshark.Core;

public enum BoardGameKind { FiveDice, CrosswordTiles, ColorMatch, Mystery, Guild, Skyline, BrightTrial, Airship, Crowns, CrystalKings, AetherFour, Phantom, Wyrms, Quips, Dominion, Blackjack, GoFish, War, Hearts, Spades, Euchre }
public sealed record LetterPlacement(int Cell,int RackIndex,char Letter=' ');
public sealed record BoardMove(string Kind,int Value=0,LetterPlacement[]? Tiles=null,int Color=-1,bool LastCall=false,CaseTheory? Theory=null,CaseEvidence? Evidence=null,GuildTrade? Trade=null,int Promotion=0,BoardDiceStyle? DiceStyle=null,int[]? Choices=null,bool Alone=false);
public sealed record BoardGameView(BoardGameKind Kind,int Turn,int SeatCount,bool Finished,int[] Winners,bool[] Conceded,
    int[] Totals,string Message,int[]? Dice=null,int Rolls=0,int?[][]? Cards=null,string? Grid=null,
    string? Rack=null,int Bag=0,ColorMatchView? ColorMatch=null,MysteryView? Mystery=null,int DiceHeld=0,int[]? FinalDice=null,int[]? BlankCells=null,long ActionRevision=0,string[]? CompletedPlayers=null,int? CompletedViewer=null,GuildView? Guild=null,SkylineView? Skyline=null,BrightTrialView? BrightTrial=null,ClassicGridView? Classic=null,FleetView? Fleet=null,PhantomView? Phantom=null,WyrmView? Wyrms=null,BoardDiceRoll? DiceRoll=null,QuipView? Quips=null,DominionView? Dominion=null,CardView? CardTable=null);

public sealed partial class BoardGame
{
    public const int GridSize=13;
    public static IReadOnlyList<string> DiceCategories {get;}=Array.AsReadOnly(new[]{
        "Ones","Twos","Threes","Fours","Fives","Sixes","Three alike","Four alike","Full house",
        "Small straight","Large straight","Five alike","Chance"});
    private static readonly Lazy<HashSet<string>> Lexicon=new(()=>
    {
        using var stream=typeof(BoardGame).Assembly.GetManifestResourceStream("Poolshark.Enable")!;
        using var reader=new StreamReader(stream);
        var words=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while(reader.ReadLine() is { } word)if(word.Length<=GridSize)words.Add(word);
        return words;
    });
    private readonly BoardGameKind kind;
    private readonly int seats;
    private readonly bool[] conceded;
    private readonly int[] scores;
    private readonly int?[][] cards;
    private readonly List<char>[] racks;
    private readonly List<char> bag=[];
    private readonly char[] grid=new char[GridSize*GridSize];
    private readonly bool[] blanks=new bool[GridSize*GridSize];
    private readonly int[] dice=new int[5];
    private int[]? lastScoredDice;
    private BoardDiceRoll? lastDiceRoll;
    private int turn,rolls,passes,diceHeld;
    private long actionRevision;
    private bool finished;
    private string message="";

    public BoardGame(BoardGameKind kind,int seats,int guildRounds=12,Random? guildRandom=null,QuipPack quipPacks=QuipPack.All,int quipTarget=7,int quipTimer=0,TrialQuestionDeck? trialDeck=null,TrickRules rules=0)
    {
        if(!ValidTrickRules(kind,rules)||TrickGame(kind)&&seats!=4)throw new ArgumentException("Invalid trick table");
        trickRules=rules;
        if(IsCardGame(kind)&&kind!=BoardGameKind.Blackjack&&seats<2||!Enum.IsDefined(kind)||seats<1||seats>MaximumBoardSeats(kind)||kind==BoardGameKind.Quips&&(seats<3||!ValidQuipOptions(quipPacks,quipTarget,quipTimer))||(kind is BoardGameKind.CrosswordTiles or BoardGameKind.Dominion)&&(seats is <2 or >4)||kind==BoardGameKind.ColorMatch&&seats<2||kind==BoardGameKind.Mystery&&seats<3||kind==BoardGameKind.Guild&&(seats is <2 or >8||guildRounds is not (0 or 8 or 12 or 16))||(kind is BoardGameKind.Skyline or BoardGameKind.BrightTrial||IsNewClassic(kind))&&(seats<MinimumBoardSeats(kind)||seats>MaximumBoardSeats(kind)))
            throw new ArgumentOutOfRangeException(nameof(seats));
        this.kind=kind;this.seats=seats;
        conceded=new bool[seats];scores=new int[seats];
        cards=Enumerable.Range(0,seats).Select(_=>new int?[DiceCategories.Count]).ToArray();
        racks=Enumerable.Range(0,seats).Select(_=>new List<char>()).ToArray();
        Array.Fill(grid,'.');
        if(IsCardGame(kind)){InitCards();return;}
        if(kind==BoardGameKind.Dominion){InitializeDominion();return;}
        if(kind==BoardGameKind.Quips){InitializeQuips(quipPacks,quipTarget,quipTimer);return;}
        if(kind==BoardGameKind.ColorMatch){InitializeColorMatch();return;}
        if(kind==BoardGameKind.Mystery){InitializeMystery();return;}
        if(kind==BoardGameKind.Guild){InitializeGuild(guildRounds,guildRandom);UpdateGuildScores();return;}
        if(kind==BoardGameKind.Skyline){InitializeSkyline();return;}
        if(kind==BoardGameKind.BrightTrial){InitializeBrightTrial(trialDeck);return;}
        if(IsNewClassic(kind)){InitializeClassic();return;}
        if(kind!=BoardGameKind.CrosswordTiles)return;
        const string distribution="AAAAAAAAAB BCCDDD EEEEEEEEEEEE FFGGG HHIIIIIIIII JKLLLLMMNNNNNN OOOOOOOOPPQ RRRRRRSSSSTTTTTT UUUUVVWWXYYZ??";
        bag.AddRange(distribution.Where(c=>c!=' '));
        foreach(var rack in racks)Fill(rack);
    }

    private char Draw()
    {
        int index=RandomNumberGenerator.GetInt32(bag.Count);
        char letter=bag[index];bag[index]=bag[^1];bag.RemoveAt(bag.Count-1);
        return letter;
    }
    private void Fill(List<char> rack){while(rack.Count<7&&bag.Count>0)rack.Add(Draw());}
    public bool Active(int seat)=>seat>=0&&seat<seats&&!conceded[seat];
    public int Turn=>turn;
    public bool Finished=>finished;
    public BoardGameView View(int viewer)
    {
        int[] winners=[];
        if(finished)
        {
            int[] eligible=Enumerable.Range(0,seats).Where(Active).ToArray();
            if(TrickGame(kind))winners=TrickWinners(eligible);
            else if(kind==BoardGameKind.Mystery)winners=eligible.Where(i=>scores[i]>0).ToArray();
            else if(kind==BoardGameKind.Dominion)winners=DominionWinners(eligible);
            else if(eligible.Length>0)winners=eligible.Where(i=>scores[i]==eligible.Max(j=>scores[j])).ToArray();
        }
        return new(kind,turn,seats,finished,winners,[..conceded],[..scores],message,
            kind==BoardGameKind.FiveDice?[..dice]:null,rolls,
            kind==BoardGameKind.FiveDice?cards.Select(c=>c.ToArray()).ToArray():null,
            kind==BoardGameKind.CrosswordTiles?new string(grid):null,
            kind==BoardGameKind.CrosswordTiles&&Active(viewer)&&!finished?new string(racks[viewer].ToArray()):null,bag.Count,kind==BoardGameKind.ColorMatch?GetColorView(viewer):null,kind==BoardGameKind.Mystery?GetMysteryView(viewer):null,rolls>0?diceHeld:0,finished&&lastScoredDice is not null?[..lastScoredDice]:null,
            kind==BoardGameKind.CrosswordTiles?Enumerable.Range(0,grid.Length).Where(i=>blanks[i]).ToArray():null,actionRevision,Guild:kind==BoardGameKind.Guild?GuildSnapshot(viewer):null,Skyline:kind==BoardGameKind.Skyline?SkylineSnapshot(viewer):null,BrightTrial:kind==BoardGameKind.BrightTrial?BrightTrialSnapshot():null,Classic:kind is BoardGameKind.Crowns or BoardGameKind.CrystalKings or BoardGameKind.AetherFour?ClassicSnapshot():null,Fleet:kind==BoardGameKind.Airship?FleetSnapshot(viewer):null,Phantom:kind==BoardGameKind.Phantom?PhantomSnapshot(viewer):null,Wyrms:kind==BoardGameKind.Wyrms?WyrmSnapshot():null,DiceRoll:lastDiceRoll,Quips:kind==BoardGameKind.Quips?QuipSnapshot(viewer):null,Dominion:kind==BoardGameKind.Dominion?DominionSnapshot():null,CardTable:IsCardGame(kind)?CardsFor(viewer):null);
    }

    public bool Apply(int seat,BoardMove move,out string error)
    {
        if(!ApplyMove(seat,move,out error))return false;
        if(move.Kind!="concede")actionRevision++;
        return true;
    }

    private bool ApplyMove(int seat,BoardMove move,out string error)
    {
        if(IsCardGame(kind)){error="That card action is unavailable.";return CardAction(seat,move);}
        if(kind==BoardGameKind.Dominion)return ApplyDominion(seat,move,out error);
        if(kind==BoardGameKind.Quips)return ApplyQuip(seat,move,out error);
        if(IsNewClassic(kind))return ApplyClassic(seat,move,out error);
        if(kind==BoardGameKind.Skyline)return ApplySkyline(seat,move,out error);
        if(kind==BoardGameKind.BrightTrial)return ApplyBrightTrial(seat,move,out error);
        if(kind==BoardGameKind.Guild)return ApplyGuild(seat,move,out error);
        if(kind==BoardGameKind.Mystery)return ApplyMystery(seat,move,out error);
        error="That action is unavailable.";
        if(finished||!Active(seat))return false;
        if(move.Kind=="concede")
        {
            conceded[seat]=true;
            message=$"Seat {seat+1} conceded.";
            if(conceded.Count(c=>!c)<=1){finished=true;return true;}
            if(turn==seat){rolls=0;Array.Clear(dice);drawnCard=-1;AdvanceTurn();}
            return true;
        }
        if(seat!=turn){error="Wait for your turn.";return false;}
        return kind switch
        {
            BoardGameKind.FiveDice=>ApplyDice(move),
            BoardGameKind.ColorMatch=>ApplyColor(move,out error),
            _=>ApplyTiles(move,out error)
        };
    }

    private bool ApplyDice(BoardMove move)
    {
        if(move.Kind=="roll"&&rolls<3&&move.Value is >=0 and <=31)
        {
            diceHeld=rolls==0?0:move.Value;
            for(int i=0;i<5;i++)if((diceHeld&(1<<i))==0)dice[i]=RandomNumberGenerator.GetInt32(1,7);
            RecordDiceRoll(turn,move,dice);
            rolls++;message=$"Seat {turn+1} rolled.";return true;
        }
        if(move.Kind!="score"||rolls==0||move.Value<0||move.Value>=DiceCategories.Count||cards[turn][move.Value].HasValue)
            return false;
        var card=cards[turn];
        int points=DiceScore(dice,move.Value);
        lastScoredDice=[..dice];
        card[move.Value]=points;
        var (upper,bonus,lower)=DiceBreakdown(card);
        scores[turn]=upper+bonus+lower;
        message=$"Seat {turn+1} scored {points} for {DiceCategories[move.Value]}.";
        rolls=0;Array.Clear(dice);
        if(Enumerable.Range(0,seats).Where(Active).All(i=>cards[i].All(x=>x.HasValue)))finished=true;
        else Advance();
        return true;
    }
    public static (int Upper,int Bonus,int Lower) DiceBreakdown(int?[] card)
    {
        int upper=0,lower=0;
        for(int i=0;i<card.Length;i++){
            if(i<6)upper+=card[i]??0;
            else lower+=card[i]??0;
        }
        return (upper,upper>=63?35:0,lower);
    }

    public static int DiceScore(int[] faces,int category)
    {
        var counts=new int[7];
        foreach(var face in faces)counts[face]++;
        if(category is >=0 and <6)return counts[category+1]*(category+1);
        int total=faces.Sum(), longest=0, run=0;
        for(int i=1;i<=6;i++){run=counts[i]>0?run+1:0;longest=Math.Max(longest,run);}
        return category switch
        {
            6=>counts.Max()>=3?total:0, 7=>counts.Max()>=4?total:0,
            8=>counts.Contains(3)&&counts.Contains(2)?25:0, 9=>longest>=4?30:0,
            10=>longest>=5?40:0,11=>counts.Contains(5)?50:0,12=>total,_=>0
        };
    }
    private void Advance()
    {
        AdvanceTurn();
    }

    public static int LetterValue(char c)=>c switch
    {
        'D' or 'G'=>2, 'B' or 'C' or 'M' or 'P'=>3, 'F' or 'H' or 'V' or 'W' or 'Y'=>4,
        'K'=>5, 'J' or 'X'=>8, 'Q' or 'Z'=>10,'?'=>0,_=>1
    };
    public static (int Letter,int Word) Bonus(int cell)
    {
        int row=cell/GridSize,col=cell%GridSize;
        if(cell==84||(row is 2 or 10)&&(col is 2 or 10))return (1,2);
        if((row is 0 or 12)&&col==6||row==6&&(col is 0 or 12))return (1,3);
        if((row is 3 or 9)&&(col is 0 or 6 or 12)||(col is 3 or 9)&&(row is 0 or 6 or 12))return (3,1);
        if((row is 1 or 4 or 8 or 11)&&(col is 1 or 4 or 8 or 11))return (2,1);
        return (1,1);
    }

    private bool ApplyTiles(BoardMove move,out string error,bool preview=false,Action<int>? onScore=null)
    {
        error="Choose rack tiles and board squares.";
        var rack=racks[turn];
        if(move.Kind=="pass")
        {message=$"Seat {turn+1} passed.";EndWordTurn(false);return true;}
        if(move.Kind=="exchange")
        {
            int mask=move.Value;
            var indices=Enumerable.Range(0,rack.Count).Where(i=>(mask&(1<<i))!=0).ToArray();
            if(mask<=0||mask>=(1<<rack.Count)||indices.Length==0||bag.Count<7)
            {error="Select tiles to exchange. At least seven tiles must remain in the bag.";return false;}
            var returned=indices.Select(i=>rack[i]).ToArray();
            foreach(int i in indices.Reverse())rack.RemoveAt(i);
            Fill(rack);bag.AddRange(returned);
            message=$"Seat {turn+1} exchanged {returned.Length} tiles.";EndWordTurn(false);return true;
        }
        if(move.Kind!="place"||move.Tiles is not {Length:>=1 and <=7} tiles)return false;
        if(tiles.Any(t=>t is null||t.Cell<0||t.Cell>=grid.Length||grid[t.Cell]!='.'||t.RackIndex<0||t.RackIndex>=rack.Count)||
           tiles.Select(t=>t.Cell).Distinct().Count()!=tiles.Length||tiles.Select(t=>t.RackIndex).Distinct().Count()!=tiles.Length)
            return false;
        var placed=new Dictionary<int,(char Letter,bool Blank)>();
        foreach(var tile in tiles)
        {
            char source=rack[tile.RackIndex];
            char letter=source=='?'?char.ToUpperInvariant(tile.Letter):source;
            if(letter<'A'||letter>'Z'){error="Assign a letter A–Z to each blank.";return false;}
            placed.Add(tile.Cell,(letter,source=='?'));
        }
        int first=tiles[0].Cell;
        bool row=tiles.All(t=>t.Cell/GridSize==first/GridSize), column=tiles.All(t=>t.Cell%GridSize==first%GridSize);
        if(!row&&!column){error="New tiles must lie in one row or column.";return false;}
        bool opening=grid.All(c=>c=='.');
        if(opening&&!placed.ContainsKey(84)){error="The first word must cover the center.";return false;}
        int step=row?1:GridSize;
        if(tiles.Length>1)
        {
            int start=placed.Keys.Min(),end=placed.Keys.Max();
            for(int p=start;p<=end;p+=step)if(grid[p]=='.'&&!placed.ContainsKey(p))
            {error="Fill the gaps in your word.";return false;}
        }
        var words=new Dictionary<(int,int),int[]>();
        bool Neighbor(int p,int q,int delta)=>q>=0&&q<grid.Length&&(delta==GridSize||p/GridSize==q/GridSize);
        bool Occupied(int p)=>grid[p]!='.'||placed.ContainsKey(p);
        foreach(int cell in placed.Keys)foreach(int delta in new[]{1,GridSize})
        {
            int start=cell;
            while(Neighbor(start,start-delta,delta)&&Occupied(start-delta))start-=delta;
            var line=new List<int>{start};
            for(int p=start;Neighbor(p,p+delta,delta)&&Occupied(p+delta);p+=delta)line.Add(p+delta);
            if(line.Count>1)words.TryAdd((start,delta),line.ToArray());
        }
        if(words.Count==0||!opening&&!words.Values.Any(w=>w.Any(p=>!placed.ContainsKey(p))))
        {error="Form a word connected to the board.";return false;}
        int points=0;
        var labels=new List<string>();
        foreach(var word in words.Values)
        {
            var label=new string(word.Select(p=>placed.TryGetValue(p,out var item)?item.Letter:grid[p]).ToArray());
            if(!Lexicon.Value.Contains(label)){error=$"{label} is not in the ENABLE word list.";return false;}
            labels.Add(label);
            int subtotal=0,multiplier=1;
            foreach(int p in word)
            {
                if(placed.TryGetValue(p,out var item))
                {var bonus=Bonus(p);subtotal+=(item.Blank?0:LetterValue(item.Letter))*bonus.Letter;multiplier*=bonus.Word;}
                else if(!blanks[p])subtotal+=LetterValue(grid[p]);
            }
            points+=subtotal*multiplier;
        }
        points+=tiles.Length==7?40:0;
        if(preview){onScore?.Invoke(points);return true;}
        foreach(var (cell,item) in placed){grid[cell]=item.Letter;blanks[cell]=item.Blank;}
        foreach(int i in tiles.Select(t=>t.RackIndex).OrderDescending())rack.RemoveAt(i);
        Fill(rack);scores[turn]+=points;
        message=$"Seat {turn+1}: {string.Join(", ",labels)} +{points}.";
        EndWordTurn(true);
        return true;
    }
    private void EndWordTurn(bool scored)
    {
        passes=scored?0:passes+1;
        bool outOfTiles=scored&&racks[turn].Count==0;
        if(outOfTiles||passes>=2*conceded.Count(c=>!c))
        {
            foreach(int i in Enumerable.Range(0,seats).Where(Active))
            {
                int left=racks[i].Sum(LetterValue);
                scores[i]-=left;
                if(outOfTiles&&i!=turn)scores[turn]+=left;
            }
            finished=true;
        }
        else Advance();
    }
}





