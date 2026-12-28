namespace Poolshark.Core;

public enum GameKind { EightBall, NineBall, TenBall, Cutthroat, LastCueStanding }
public enum ClothSpeed { Standard, Slow, Fast }
public enum PocketSize { Standard, Casual, Tournament }
public enum Skill { Slop, CallEightPocket, CallBallAndPocket }
public enum TableStyle { Graphite, TournamentBlue, Walnut, ArtDeco, Heritage, Carbon }
public enum CueStyle { Maple, Ebony, Rosewood, Azure, EmeraldBrass, VioletPearl, EmberCopper, IceSilver, MidnightGold, CherryIvory, JadeLacquer, Prism }
public enum BreakChoice { Alternate, First, Second, Random }
public enum GuideMode { Off, Limited, Full }
public readonly record struct MatchOptions(GameKind Game=GameKind.EightBall, Skill Skill=Skill.Slop,TableStyle Table=TableStyle.Graphite,bool Guides=false,int ShotClockSeconds=0,bool Doubles=false,BreakChoice Break=BreakChoice.Alternate,GuideMode? AimGuide=null,bool WinnerStays=false,DartDistance? Darts=null,BowlingFormat? Bowling=null,int? Poker=null,int PokerBots=0,BoardGameKind? BoardGame=null,int BoardSeats=2,int GuildRounds=12,QuipPack QuipPacks=QuipPack.All,int QuipTarget=7,int QuipTimer=0,bool FlexibleBoardLobby=false,ClothSpeed Cloth=ClothSpeed.Standard,PocketSize Pockets=PocketSize.Standard,int PoolPlayers=2,PokerGame Variant=PokerGame.Holdem,TrickRules Rules=0,BowlMode LaneMode=0,LaneOil Oil=0,LaneStyle Lane=0)
{
    public GuideMode EffectiveGuide=>AimGuide??(Guides?GuideMode.Full:GuideMode.Off);
    public MatchOptions WithGuide(GuideMode mode)=>this with { AimGuide=mode,Guides=mode==GuideMode.Full };
    public bool PartyPool=>Game is GameKind.Cutthroat or GameKind.LastCueStanding;
    public bool RotationPool=>Game is GameKind.NineBall or GameKind.TenBall;
    public bool RequiresCards=>Poker is not null&&Variant!=PokerGame.Holdem||BoardGame is {} k&&Poolshark.Core.BoardGame.IsCardGame(k);
    public bool RequiresPoolUpdate=>PartyPool||Game==GameKind.TenBall||Cloth!=ClothSpeed.Standard||Pockets!=PocketSize.Standard;
    public int SeatsRequired =>PartyPool?(Game==GameKind.Cutthroat?3:PoolPlayers): BoardGame is not null?BoardSeats:Poker??(Bowling is { } b?BowlingMatch.Seats(b):Doubles?4:2);
    public bool TeamPlay=>Doubles||Bowling is { } b&&BowlingMatch.Teams(b);
    public string FormatLabel=>PartyPool?$"{SeatsRequired} players":BoardGame is not null?$"{BoardSeats} players":Poker is int cap?$"Up to {cap} seats":TeamPlay?$"{SeatsRequired/2}v{SeatsRequired/2}":Bowling is null?"Singles":$"{SeatsRequired}-player singles";
    public bool Valid => Poolshark.Core.BoardGame.ValidTrickRules(BoardGame,Rules)&&Enum.IsDefined(Variant)&&(Poker is null||Poker<=Variant.Limit())&& Enum.IsDefined(Cloth)&&Enum.IsDefined(Pockets)&&
        (!RequiresPoolUpdate||BoardGame is null&&Poker is null&&Darts is null&&Bowling is null)&&
        (!PartyPool||!Doubles&&!WinnerStays&&SeatsRequired is >=2 and <=8)&& (!FlexibleBoardLobby||BoardGame is not null)&&Enum.IsDefined(Game) && Enum.IsDefined(Skill) && Enum.IsDefined(Table) && Enum.IsDefined(Break) &&
        (AimGuide is null || Enum.IsDefined(AimGuide.Value)) && ShotClockSeconds is (0 or 60) && (!WinnerStays||!Doubles) &&
        (Darts is null || (Enum.IsDefined(Darts.Value)&&!Doubles&&ShotClockSeconds==0&&Game==GameKind.EightBall&&Skill==Skill.Slop)) &&
        (Game==GameKind.EightBall || Skill==Skill.Slop) &&
        (Bowling is null || Enum.IsDefined(Oil)&&Enum.IsDefined(Lane)&&BowlingMatch.Supports(LaneMode,Bowling.Value)&&Enum.IsDefined(Bowling.Value)&&Darts is null&&!Doubles&&!WinnerStays&&ShotClockSeconds==0) && (PokerBots==0||Poker is int cap&&PokerBots>=0&&PokerBots<cap) && (Poker is null || Poker is >=2 and <=10 && Bowling is null&&Darts is null&&!Doubles&&!WinnerStays&&ShotClockSeconds==0) &&
        (BoardGame is null || Enum.IsDefined(BoardGame.Value)&&(BoardGame!=BoardGameKind.Guild||GuildRounds is 0 or 8 or 12 or 16)&&(BoardGame!=BoardGameKind.Quips||Poolshark.Core.BoardGame.ValidQuipOptions(QuipPacks,QuipTarget,QuipTimer))&&BoardSeats>=Poolshark.Core.BoardGame.MinimumBoardSeats(BoardGame.Value)&&BoardSeats<=Poolshark.Core.BoardGame.MaximumBoardSeats(BoardGame.Value)&&Poker is null&&Bowling is null&&Darts is null&&!Doubles&&!WinnerStays&&ShotClockSeconds==0);
    public int Breaker(int rack) => Break switch
    {
        BreakChoice.First=>0,BreakChoice.Second=>1,
        BreakChoice.Random=>System.Security.Cryptography.RandomNumberGenerator.GetInt32(PartyPool?SeatsRequired:2),
        _=>(rack-1)%(PartyPool?SeatsRequired:2)
    };
    public string GameLabel => BoardGame is { } board?(board switch {BoardGameKind.Hearts=>"Hearts",BoardGameKind.Euchre=>"Euchre",BoardGameKind.Spades=>"Spades",BoardGameKind.War=>"War",BoardGameKind.Blackjack=>"Blackjack",BoardGameKind.GoFish=>"Go Fish",BoardGameKind.FiveDice=>"Five Dice",BoardGameKind.CrosswordTiles=>"Crossword Tiles",BoardGameKind.Mystery=>Poolshark.Core.BoardGame.MysteryTitle,BoardGameKind.Guild=>Poolshark.Core.BoardGame.GuildTitle,BoardGameKind.Skyline=>Poolshark.Core.BoardGame.SkylineTitle,BoardGameKind.BrightTrial=>Poolshark.Core.BoardGame.BrightTrialTitle,BoardGameKind.Airship=>Poolshark.Core.BoardGame.AirshipTitle,BoardGameKind.Crowns=>Poolshark.Core.BoardGame.CrownsTitle,BoardGameKind.CrystalKings=>Poolshark.Core.BoardGame.CrystalKingsTitle,BoardGameKind.AetherFour=>Poolshark.Core.BoardGame.AetherFourTitle,BoardGameKind.Phantom=>Poolshark.Core.BoardGame.PhantomTitle,BoardGameKind.Wyrms=>Poolshark.Core.BoardGame.WyrmsTitle,BoardGameKind.Quips=>Poolshark.Core.BoardGame.QuipsTitle,BoardGameKind.Dominion=>Poolshark.Core.BoardGame.DominionTitle,_=>Poolshark.Core.BoardGame.GemsTitle}):Poker is not null?Variant.Title():Bowling is not null?LaneMode==0?"Bowling":$"Bowling · {LaneMode}":Darts is not null?"Darts 501":Game switch {GameKind.NineBall=>"9-ball",GameKind.TenBall=>"10-ball",GameKind.Cutthroat=>"Cutthroat",GameKind.LastCueStanding=>"Last Cue Standing",_=>"8-ball"};
    public string SkillLabel => BoardGame is not null?"Board Games":Poker is not null?"No-limit / Play chips":Bowling is not null?"Ten-pin":Darts is not null?"Double out":Game==GameKind.TenBall?"Call ball + pocket":Game!=GameKind.EightBall?"Standard":Skill switch
        { Skill.CallEightPocket=>"Call the 8 pocket",Skill.CallBallAndPocket=>"Call ball + pocket",_=>"Slop" };
}

public static class NineBall
{
    public static Ruling Resolve(EightBallState s,IReadOnlySet<int> before,IReadOnlyList<ShotEvent> events,bool pushOut=false)
        =>ResolveRotation(s,before,events,pushOut,true);

    internal static Ruling ResolveRotation(EightBallState s,IReadOnlySet<int> before,IReadOnlyList<ShotEvent> events,bool pushOut,bool nineBall=false)
    {
        bool isBreak=s.Phase==EightBallPhase.Break;
        pushOut &= s.PushAvailable && !isBreak;
        var balls=events.Where(e=>e.Kind==ShotEventKind.Pocket).Select(e=>e.Ball).ToHashSet();
        int first=-1,target=-1;
        for(int i=0;i<events.Count;i++)
            if(events[i] is {Kind:ShotEventKind.Contact} e && (e.Ball==0||e.Other==0))
            { first=i;target=e.Ball==0?e.Other:e.Ball;break; }

        var after=events.Skip(first+1);
        bool potted=balls.Any(b=>b!=0), nine=nineBall&&balls.Contains(9);
        var foul=balls.Contains(0)?Foul.Scratch:!pushOut && first<0?Foul.NoContact:
            !pushOut && target!=before.DefaultIfEmpty(9).Min()?Foul.WrongFirstBall:Foul.None;
        if(foul==Foul.None && !pushOut && !after.Any(e=>e.Kind is ShotEventKind.Pocket or ShotEventKind.Cushion))
            foul=Foul.NoRailOrPocket;
        if(foul==Foul.None && isBreak && !potted &&
           after.Where(e=>e.Kind==ShotEventKind.Cushion&&e.Ball!=0).Select(e=>e.Ball).Distinct().Count()<4)
            foul=Foul.IllegalBreak;

        int opponent=1-s.Shooter;
        int previous=s.Shooter==0?s.FoulsZero:s.FoulsOne;
        int count=foul==Foul.None?0:previous+1;
        var next=s with
        {
            Phase=EightBallPhase.OpenTable, Shooter=opponent, BallInHand=foul!=Foul.None,
            PushAvailable=false, PushDecision=false,
            FoulsZero=s.Shooter==0?count:s.FoulsZero, FoulsOne=s.Shooter==1?count:s.FoulsOne
        };
        if(foul!=Foul.None)
        {
            if(count>=3) next=next with { Phase=EightBallPhase.Finished, Winner=opponent,BallInHand=false };
            return new(next,foul,RespotNine:nine);
        }
        if(pushOut) return new(next with {PushDecision=true},Foul.None,RespotNine:nine);
        if(nine) return new(next with { Phase=EightBallPhase.Finished,Winner=s.Shooter },Foul.None);
        return new(next with { Shooter=potted?s.Shooter:opponent,PushAvailable=isBreak },Foul.None);
    }
}






