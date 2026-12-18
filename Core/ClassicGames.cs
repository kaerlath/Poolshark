using System.Numerics;
using System.Security.Cryptography;
using ChessEngine.Engine;

namespace Poolshark.Core;

public sealed record GridAction(int From,int To,int Promotion=0);
public sealed record ClassicGridView(string Board,GridAction[] Legal,int[] Captured,int[] WinnersLine,int Locked,string[] History,bool Check=false,int DrawOffer=-1);
public sealed record WyrmView(int[] Positions,int[] Tokens,bool[] HasRolled,int Roll,int Rider,int Start,int Landing,int End,long RollNumber);
public sealed partial class BoardGame
{
    public const string CrownsTitle="Crowns of Eorzea",CrystalKingsTitle="Crystal Kings",AetherFourTitle="Aether Four",WyrmsTitle="Wyrms & Waygates",AirshipTitle="Airship Command",PhantomTitle="The Phantom of Ul'dah";
    public static bool IsNewClassic(BoardGameKind k)=>k is BoardGameKind.Crowns or BoardGameKind.CrystalKings or BoardGameKind.AetherFour or BoardGameKind.Wyrms or BoardGameKind.Airship or BoardGameKind.Phantom;
    private char[] classicBoard=[];
    private readonly List<string> classicHistory=[];
    private int classicLocked=-1,classicQuiet,classicDrawOffer=-1;
    private readonly HashSet<int> classicCaptured=[];
    private readonly Dictionary<string,int> classicRepeats=[];
    private int[] classicWinningLine=[];
    private Position? chess;
    private static readonly object ChessSearchGate=new();
    private const string InitialFen="rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    private const string ChessPieces="KQRBNPkqrbnp";
    private void InitializeClassic()
    {
        if(kind==BoardGameKind.Crowns){chess=Position.FromFen(InitialFen);CountChessPosition();return;}
        if(kind==BoardGameKind.CrystalKings)
        {
            classicBoard=Enumerable.Repeat('.',64).ToArray();
            for(int i=0;i<64;i++)if(((i/8+i%8)&1)==1)classicBoard[i]=i<24?'a':i>=40?'c':'.';
            CountCheckPosition();return;
        }
        if(kind==BoardGameKind.AetherFour){classicBoard=Enumerable.Repeat('.',42).ToArray();return;}
        if(kind==BoardGameKind.Wyrms){InitializeWyrms();return;}
        if(kind==BoardGameKind.Airship){InitializeAirship();return;}
        InitializePhantom();
    }
    private void ClassicWin(int winner){scores[winner]=1;finished=true;message=$"Seat {winner+1} wins.";}
    private void ClassicDraw(string reason){Array.Clear(scores);finished=true;message=reason;}
    private bool ClassicConcede(int seat)
    {
        conceded[seat]=true;message=$"Seat {seat+1} conceded.";
        if(conceded.Count(c=>!c)<=1){int winner=Array.FindIndex(conceded,c=>!c);if(winner>=0)ClassicWin(winner);else finished=true;return true;}
        if(turn==seat)AdvanceTurn();
        return true;
    }
    private bool ApplyClassic(int seat,BoardMove move,out string error)
    {
        error="Invalid game action.";
        if(finished||!Active(seat))return false;
        if(kind==BoardGameKind.Airship)return ApplyAirship(seat,move,out error);
        if(kind==BoardGameKind.Phantom)return ApplyPhantom(seat,move,out error);
        if(kind==BoardGameKind.Wyrms)return ApplyWyrms(seat,move,out error);
        if(move.Kind=="concede")return ClassicConcede(seat);
        if(move.Kind=="offer-draw"&&kind is BoardGameKind.Crowns or BoardGameKind.CrystalKings){classicDrawOffer=seat;message=$"Seat {seat+1} offered a draw.";return true;}
        if(move.Kind=="accept-draw"&&classicDrawOffer>=0&&classicDrawOffer!=seat){ClassicDraw("Draw by agreement.");return true;}
        if(move.Kind=="decline-draw"&&classicDrawOffer>=0&&classicDrawOffer!=seat){classicDrawOffer=-1;message="Draw offer declined.";return true;}
        if(turn!=seat){error="Wait for your turn.";return false;}
        return kind switch{BoardGameKind.Crowns=>ApplyChess(move,out error),BoardGameKind.CrystalKings=>ApplyCheckers(move,out error),_=>ApplyFour(move,out error)};
    }
    private BoardMove ChooseClassicBot(ComputerSkill skill,Random random)=>kind switch
    {
        BoardGameKind.Crowns=>ChooseChess(skill,random),BoardGameKind.CrystalKings=>ChooseCheckers(skill,random),
        BoardGameKind.AetherFour=>ChooseFour(skill,random),BoardGameKind.Wyrms=>new("wyrm-roll"),
        BoardGameKind.Airship=>ChooseAirship(skill,random),_=>ChoosePhantom(skill,random)
    };
    private static string Coord(int pos)=>$"{(char)('a'+pos%8)}{8-pos/8}";
    private List<ChessEngine.Engine.Move> ChessMoves(Position p){var list=new List<ChessEngine.Engine.Move>();MoveGen.GenerateLegal(p,list);return list;}
    private string ChessBoardText()=>new(chess!.PieceOn.Select(p=>p==Position.EMPTY?'.':ChessPieces[p]).ToArray());
    private string ChessFen()
    {
        var board=ChessBoardText();var ranks=new List<string>();
        for(int r=0;r<8;r++){string rank="";int empty=0;for(int c=0;c<8;c++){char v=board[r*8+c];if(v=='.'){empty++;continue;}if(empty>0){rank+=empty;empty=0;}rank+=v;}if(empty>0)rank+=empty;ranks.Add(rank);}
        string castle="";if((chess!.CastleRights&1)!=0)castle+="K";if((chess.CastleRights&2)!=0)castle+="Q";if((chess.CastleRights&4)!=0)castle+="k";if((chess.CastleRights&8)!=0)castle+="q";
        return $"{string.Join("/",ranks)} {(chess.SideToMove==0?"w":"b")} {(castle.Length==0?"-":castle)} {(chess.EpSquare<0?"-":Coord(chess.EpSquare))} {chess.HalfmoveClock} {chess.FullMove}";
    }
    private int CountChessPosition()
    {
        string[] fen=ChessFen().Split(' ');
        if(chess!.EpSquare>=0&&!ChessMoves(chess).Any(m=>m.Flag==MoveFlag.EnPassant))fen[3]="-";
        string key=string.Join(" ",fen.Take(4));return classicRepeats[key]=classicRepeats.GetValueOrDefault(key)+1;
    }
    private bool ChessInsufficient()
    {
        var pieces=chess!.PieceOn.Select((v,i)=>(v,i)).Where(p=>p.v!=Position.EMPTY&&p.v%6!=0).ToArray();
        if(pieces.Length==0)return true;
        if(pieces.Any(p=>p.v%6 is 1 or 2 or 5))return false;
        if(pieces.Length==1)return true;
        return pieces.All(p=>p.v%6==3)&&pieces.Select(p=>(p.i/8+p.i%8)%2).Distinct().Count()==1;
    }
    private bool ApplyChess(BoardMove move,out string error)
    {
        error="Select a legal chess move.";
        if(move.Kind!="chess-move"||move.Value is <0 or >=64||move.Color is <0 or >=64)return false;
        var options=ChessMoves(chess!).Where(m=>m.From==move.Value&&m.To==move.Color&&(!m.IsPromotion||((int)m.Promotion==(move.Promotion==0?1:move.Promotion)))).ToArray();
        if(options.Length==0)return false;
        var selected=options[0];chess!.MakeMove(selected);classicDrawOffer=-1;
        classicHistory.Add(selected.ToString());message=$"Seat {turn+1} played {selected}.";
        int repetition=CountChessPosition();int previous=turn;turn=chess.SideToMove;
        if(ChessMoves(chess).Count==0){if(MoveGen.InCheck(chess,turn)){ClassicWin(previous);message="Checkmate. "+message;}else ClassicDraw("Stalemate.");}
        else if(ChessInsufficient())ClassicDraw("Draw: insufficient material.");
        else if(chess.HalfmoveClock>=100)ClassicDraw("Draw: fifty-move rule.");
        else if(repetition>=3)ClassicDraw("Draw: threefold repetition.");
        else if(MoveGen.InCheck(chess,turn))message+=" Check.";
        return true;
    }
    private BoardMove ChooseChess(ComputerSkill skill,Random random)
    {
        var clone=Position.FromFen(ChessFen());var legal=ChessMoves(clone);
        ChessEngine.Engine.Move move;
        if(skill==ComputerSkill.Beginner&&random.Next(3)==0)move=legal[random.Next(legal.Count)];
        else
        {
            lock(ChessSearchGate)move=BitboardSearch.FindBestMove(clone,skill switch{ComputerSkill.Beginner=>2,ComputerSkill.Intermediate=>4,_=>6},skill==ComputerSkill.Advanced?650:250,out _,out _);
            if(!legal.Any(m=>m.From==move.From&&m.To==move.To&&m.Promotion==move.Promotion))move=legal[random.Next(legal.Count)];
        }
        return new("chess-move",move.From,Color:move.To,Promotion:move.IsPromotion?(int)move.Promotion:0);
    }
    private ClassicGridView ClassicSnapshot()
    {
        GridAction[] legal=[];
        string board=kind==BoardGameKind.Crowns?ChessBoardText():new string(classicBoard);
        if(!finished)
        {
            legal=kind switch
            {
                BoardGameKind.Crowns=>ChessMoves(chess!).Select(m=>new GridAction(m.From,m.To,m.IsPromotion?(int)m.Promotion:0)).ToArray(),
                BoardGameKind.CrystalKings=>CheckLegal(classicBoard,turn,classicLocked,classicCaptured).Select(m=>new GridAction(m.From,m.To)).ToArray(),
                _=>Enumerable.Range(0,7).Where(c=>classicBoard[c]=='.').Select(c=>new GridAction(c,FourDropIndex(classicBoard,c))).ToArray()
            };
        }
        return new(board,legal,[..classicCaptured],[..classicWinningLine],classicLocked,classicHistory.TakeLast(40).ToArray(),kind==BoardGameKind.Crowns&&!finished&&MoveGen.InCheck(chess!,turn),classicDrawOffer);
    }

    // American checkers: enforce complete chains, defer removal until the chain ends.
    private sealed record CheckerJump(int From,int To,int Captured);
    private static int CheckSide(char v)=>char.ToLowerInvariant(v)=='c'?0:char.ToLowerInvariant(v)=='a'?1:-1;
    private static List<CheckerJump> CheckMovesFrom(char[] b,int side,int from,HashSet<int> pending)
    {
        var moves=new List<CheckerJump>();if(from<0||from>=64||CheckSide(b[from])!=side||pending.Contains(from))return moves;
        int row=from/8,col=from%8;
        foreach(int dr in char.IsUpper(b[from])?new[]{-1,1}:new[]{side==0?-1:1})foreach(int dc in new[]{-1,1})
        {
            int r=row+dr,c=col+dc;if(r<0||r>7||c<0||c>7)continue;int adjacent=r*8+c;
            if(b[adjacent]=='.')moves.Add(new(from,adjacent,-1));
            else if(CheckSide(b[adjacent])==1-side&&!pending.Contains(adjacent))
            {r+=dr;c+=dc;if(r>=0&&r<8&&c>=0&&c<8&&b[r*8+c]=='.')moves.Add(new(from,r*8+c,adjacent));}
        }
        return moves;
    }
    private static List<CheckerJump> CheckLegal(char[] b,int side,int locked,HashSet<int> pending)
    {
        var all=locked>=0?CheckMovesFrom(b,side,locked,pending):Enumerable.Range(0,64).SelectMany(i=>CheckMovesFrom(b,side,i,pending)).ToList();
        if(locked>=0||all.Any(m=>m.Captured>=0))return all.Where(m=>m.Captured>=0).ToList();
        return all;
    }
    private static bool PerformCheckJump(char[] b,int side,CheckerJump move,HashSet<int> pending)
    {
        char piece=b[move.From];b[move.From]='.';b[move.To]=piece;
        if(move.Captured>=0)pending.Add(move.Captured);
        bool crown=char.IsLower(piece)&&(side==0?move.To<8:move.To>=56);
        if(crown)b[move.To]=char.ToUpperInvariant(piece);
        return crown;
    }
    private int CountCheckPosition(){string key=new string(classicBoard)+turn;return classicRepeats[key]=classicRepeats.GetValueOrDefault(key)+1;}
    private bool ApplyCheckers(BoardMove move,out string error)
    {
        error="Choose a legal checkers move; captures and continuations are mandatory.";
        if(move.Kind!="check-move")return false;
        var chosen=CheckLegal(classicBoard,turn,classicLocked,classicCaptured).FirstOrDefault(m=>m.From==move.Value&&m.To==move.Color);
        if(chosen is null)return false;
        int seat=turn;bool crown=PerformCheckJump(classicBoard,seat,chosen,classicCaptured);classicDrawOffer=-1;
        classicHistory.Add($"{Coord(chosen.From)}{(chosen.Captured>=0?"×":"–")}{Coord(chosen.To)}{(crown?" crown":"")}");
        if(chosen.Captured>=0&&!crown&&CheckMovesFrom(classicBoard,seat,chosen.To,classicCaptured).Any(m=>m.Captured>=0))
        {classicLocked=chosen.To;message=$"Seat {seat+1}: continue jumping with the same crystal.";return true;}
        bool quiet=classicCaptured.Count==0&&char.IsUpper(classicBoard[chosen.To])&&!crown;
        foreach(int i in classicCaptured)classicBoard[i]='.';
        classicCaptured.Clear();classicLocked=-1;classicQuiet=quiet?classicQuiet+1:0;turn=1-seat;
        if(CheckLegal(classicBoard,turn,-1,[]).Count==0)ClassicWin(seat);
        else if(CountCheckPosition()>=3||classicQuiet>=80)ClassicDraw("Draw: repeated position or no progress.");
        else message=$"Seat {seat+1} completed the move.";
        return true;
    }
    private static IEnumerable<(CheckerJump First,char[] Result)> CheckTurns(char[] board,int side,int locked,HashSet<int> pending)
    {
        foreach(var first in CheckLegal(board,side,locked,pending))
        {
            var copy=(char[])board.Clone();var captures=new HashSet<int>(pending);bool crown=PerformCheckJump(copy,side,first,captures);
            foreach(var final in Finish(copy,first,captures,crown))yield return (first,final);
        }
        IEnumerable<char[]> Finish(char[] b,CheckerJump last,HashSet<int> taken,bool crown)
        {
            var further=last.Captured>=0&&!crown?CheckMovesFrom(b,side,last.To,taken).Where(m=>m.Captured>=0).ToArray():[];
            if(further.Length==0){foreach(int p in taken)b[p]='.';yield return b;yield break;}
            foreach(var next in further){var c=(char[])b.Clone();var t=new HashSet<int>(taken);bool promote=PerformCheckJump(c,side,next,t);foreach(var answer in Finish(c,next,t,promote))yield return answer;}
        }
    }
    private static int CheckEval(char[] board,int side)=>board.Select((p,i)=>CheckSide(p)<0?0:(CheckSide(p)==side?1:-1)*(char.IsUpper(p)?175:100+(CheckSide(p)==0?7-i/8:i/8)*3)).Sum();
    private static int CheckSearch(char[] b,int side,int depth,int alpha,int beta)
    {
        var moves=CheckTurns(b,side,-1,[]).ToArray();if(moves.Length==0)return -10000-depth;if(depth==0)return CheckEval(b,side);
        int best=-20000;foreach(var m in moves){int v=-CheckSearch(m.Result,1-side,depth-1,-beta,-alpha);best=Math.Max(best,v);alpha=Math.Max(alpha,v);if(alpha>=beta)break;}return best;
    }
    private BoardMove ChooseCheckers(ComputerSkill skill,Random random)
    {
        var moves=CheckTurns(classicBoard,turn,classicLocked,classicCaptured).ToArray();
        var choice=skill==ComputerSkill.Beginner?moves[random.Next(moves.Length)]:moves.MaxBy(m=>-CheckSearch(m.Result,1-turn,skill==ComputerSkill.Advanced?3:1,-20000,20000));
        return new("check-move",choice.First.From,Color:choice.First.To);
    }

    private static int FourDropIndex(char[] b,int col){for(int r=5;r>=0;r--)if(b[r*7+col]=='.')return r*7+col;return -1;}
    private static int[] FourLine(char[] b,int pos)
    {
        char piece=b[pos];int row=pos/7,col=pos%7;
        foreach(var (dr,dc) in new[]{(0,1),(1,0),(1,1),(1,-1)})
        {
            var line=new List<int>{pos};
            foreach(int sign in new[]{-1,1})for(int k=1;k<4;k++){int r=row+dr*k*sign,c=col+dc*k*sign;if(r<0||r>=6||c<0||c>=7||b[r*7+c]!=piece)break;line.Add(r*7+c);}
            if(line.Count>=4)return line.ToArray();
        }
        return [];
    }
    private bool ApplyFour(BoardMove move,out string error)
    {
        error="Choose an available column.";
        if(move.Kind!="four-drop"||move.Value is <0 or >6)return false;
        int pos=FourDropIndex(classicBoard,move.Value);if(pos<0)return false;int seat=turn;
        classicBoard[pos]=seat==0?'c':'a';classicHistory.Add($"Seat {seat+1} dropped in column {move.Value+1}.");
        classicWinningLine=FourLine(classicBoard,pos);if(classicWinningLine.Length>0)ClassicWin(seat);
        else if(!classicBoard.Contains('.'))ClassicDraw("Board full — draw.");
        else {turn=1-turn;message=classicHistory[^1];}
        return true;
    }
    private static int FourEvaluate(char[] b,char own)
    {
        char other=own=='c'?'a':'c';int total=0;
        for(int r=0;r<6;r++)for(int c=0;c<7;c++)
        {
            if(c==3)total+=b[r*7+c]==own?3:b[r*7+c]==other?-3:0;
            foreach(var (dr,dc) in new[]{(0,1),(1,0),(1,1),(1,-1)})
            {
                if(r+3*dr>=6||c+3*dc<0||c+3*dc>=7)continue;int a=0,o=0;
                for(int k=0;k<4;k++){char v=b[(r+k*dr)*7+c+k*dc];if(v==own)a++;if(v==other)o++;}
                if(o==0)total+=new[]{0,1,8,70,10000}[a];if(a==0)total-=new[]{0,1,8,70,10000}[o];
            }
        }
        return total;
    }
    private static readonly int[] FourOrder=[3,2,4,1,5,0,6];
    private static int FourSearch(char[] b,char own,int depth,int alpha,int beta)
    {
        if(depth==0)return FourEvaluate(b,own);
        int best=-100000;bool moved=false;
        foreach(int c in FourOrder){int i=FourDropIndex(b,c);if(i<0)continue;moved=true;b[i]=own;int score=FourLine(b,i).Length>=4?10000+depth:-FourSearch(b,own=='c'?'a':'c',depth-1,-beta,-alpha);b[i]='.';best=Math.Max(best,score);alpha=Math.Max(alpha,score);if(alpha>=beta)break;}
        return moved?best:0;
    }
    private BoardMove ChooseFour(ComputerSkill skill,Random random)
    {
        var b=(char[])classicBoard.Clone();var legal=FourOrder.Where(c=>FourDropIndex(b,c)>=0).ToArray();char own=turn==0?'c':'a';
        if(skill==ComputerSkill.Beginner&&random.Next(3)==0)return new("four-drop",legal[random.Next(legal.Length)]);
        int depth=skill switch{ComputerSkill.Beginner=>1,ComputerSkill.Intermediate=>3,_=>5};
        int best=legal.MaxBy(c=>{int i=FourDropIndex(b,c);b[i]=own;int value=FourLine(b,i).Length>=4?100000:-FourSearch(b,own=='c'?'a':'c',depth,-100000,100000);b[i]='.';return value;});return new("four-drop",best);
    }

    public static readonly IReadOnlyDictionary<int,int> Waygates=new Dictionary<int,int>{{4,24},{12,36},{20,42},{31,52},{45,66},{61,82},{75,93}};
    public static readonly IReadOnlyDictionary<int,int> WyrmSlides=new Dictionary<int,int>{{18,6},{34,14},{48,27},{57,39},{69,47},{83,60},{97,76}};
    private int[] wyrmPositions=[],wyrmTokens=[];
    private bool[] wyrmHasRolled=[];
    private int wyrmRoll,wyrmRider=-1,wyrmStart,wyrmLanding,wyrmEnd;
    private long wyrmRollNumber;
    private void InitializeWyrms(){wyrmPositions=Enumerable.Repeat(0,seats).ToArray();wyrmTokens=Enumerable.Range(0,seats).ToArray();wyrmHasRolled=new bool[seats];}
    private WyrmView WyrmSnapshot()=>new([..wyrmPositions],[..wyrmTokens],[..wyrmHasRolled],wyrmRoll,wyrmRider,wyrmStart,wyrmLanding,wyrmEnd,wyrmRollNumber);
    private bool ApplyWyrms(int seat,BoardMove move,out string error)
    {
        error="Wait for your turn or choose an adventurer before your first roll.";
        if(move.Kind=="concede")return ClassicConcede(seat);
        if(move.Kind=="wyrm-token"&&!wyrmHasRolled[seat]&&move.Value is >=0 and <12){wyrmTokens[seat]=move.Value;return true;}
        if(move.Kind!="wyrm-roll"||turn!=seat)return false;
        wyrmRoll=RandomNumberGenerator.GetInt32(1,7);wyrmRider=seat;wyrmRollNumber++;wyrmHasRolled[seat]=true;wyrmStart=wyrmPositions[seat];
        wyrmLanding=wyrmStart+wyrmRoll<=100?wyrmStart+wyrmRoll:wyrmStart;
        wyrmEnd=wyrmLanding==wyrmStart?wyrmStart:Waygates.GetValueOrDefault(wyrmLanding,WyrmSlides.GetValueOrDefault(wyrmLanding,wyrmLanding));
        wyrmPositions[seat]=wyrmEnd;message=$"Seat {seat+1} rolled {wyrmRoll}: {wyrmStart} → {wyrmEnd}."+ (wyrmLanding!=wyrmEnd?(wyrmEnd>wyrmLanding?" Waygate!":" Wyrm!"):"");
        if(wyrmEnd==100)ClassicWin(seat);else AdvanceTurn();return true;
    }
}
