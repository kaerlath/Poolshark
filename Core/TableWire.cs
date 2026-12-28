using System.Numerics;

namespace Poolshark.Core;

public sealed record BallFrame(int Id,double X,double Y,bool Pocketed,float Qx,float Qy,float Qz,float Qw);
public sealed record TableFrame(long Seq,int Tick,bool Moving,bool NeedsPlacement,bool Aborted,
    bool CanCallEight,EightBallState State,Foul? Foul,BallFrame[] Balls,GuestPresence[]? Guests=null,MatchOptions Options=default,int[]? Sunk=null,AimFrame? Aim=null,ShotClockFrame? Clock=null,SessionFrame? Session=null,MatchFeedEntry[]? Feed=null,bool Tournament=false,DartFrame? Darts=null,BowlingFrame? Bowling=null,PokerView? Poker=null,BoardGameView? Board=null,long PoolShotId=0,ShotEvent[]? ShotEvents=null,PoolSample[]? PoolSamples=null,PoolStats[]? Statistics=null);
public sealed record PoolSample(int Tick,BallFrame[] Balls);
public sealed record DartFrame(int Home,int Away,int Shooter,int DartsUsed,int? Winner,long ThrowNumber,DartThrow[] Visit,ScoredDart? Last,
    string? ResultHome=null,string? ResultAway=null);
public sealed record MatchFeedEntry(int Rack,string Text);
public sealed record SessionParticipant(string GuestId,string Name,int Wins,int Losses);
public sealed record ChallengeEntry(string GuestId,string Name);
public sealed record SessionFrame(int Rack,int HomeWins,int AwayWins,int ShooterSeat,int[] NextSeats,int[] ReadySeats,bool WaitingForPlayers,
    SessionParticipant[]? Standings=null,ChallengeEntry[]? Challenges=null,bool CanChangeSeats=false,BoardLobbyFrame? BoardLobby=null);
public sealed record BoardLobbyFrame(int Capacity,int Minimum,int Connected,bool Recruiting);
public sealed record RelayNotice(string Kind,int Seat=-1,TableFrame? Frame=null,string? Error=null,bool CanEndTable=false,int? CurrentSeat=null,string? GuestId=null,GuestTicket? Redirect=null,bool? CurrentOwner=null,bool HeartbeatSupported=false);
public sealed record RelayAction(string Kind,long Seq,double Angle=0,double Speed=0,double X=0,double Y=0,bool Call=false,int? CalledBall=null,int? CalledPocket=null,bool Push=false,double Elevation=0,CueStyle Cue=CueStyle.Maple,DartInput? Dart=null,BowlingInput? Bowl=null,PokerAction? Poker=null,int? TargetSeat=null,BoardMove? Board=null,string? TargetGuestId=null);
public sealed record PokerAction(PokerMove Move,int Target=0);

public sealed record LobbyTable(string Code,string Title,int Seats,int Viewers,MatchOptions Options=default,int[]? TeamSeats=null,bool Tournament=false,bool? AcceptingPlayers=null,int? BoardCapacity=null);
public sealed record LobbyRequest(string Name,string? Title=null,bool Spectate=false,MatchOptions Options=default,CueStyle Cue=CueStyle.Maple,int? Team=null,bool SupportsRotation=false,bool SupportsDarts=false,bool SupportsBowling=false,bool SupportsPoker=false,bool SupportsBoard=false,bool SupportsColorMatch=false,bool SupportsMysteryTravel=false,bool SupportsGuild=false,bool SupportsSkylineTrial=false,bool SupportsClassicGames=false,bool SupportsWyrmAdventure=false,bool SupportsQuips=false,bool SupportsDominion=false,bool SupportsGuildLarge=false,bool SupportsFlexibleBoardLobby=false,bool SupportsPool26=false,bool SupportsCards29=false,bool SupportsTricks=false,bool SupportsBowling33=false,bool SupportsEuchre=false)
{
    public const int MaxNameLength=96;
    public const int MaxTitleLength=80;
}
public sealed record GuestTicket(string Code,string GuestId,string Token,int Seat,bool Owner=false,bool Darts=false,bool Bowling=false,bool Poker=false,bool Board=false,bool FlexibleBoardLobby=false,bool Pool26=false,bool Cards29=false,bool Bowling33=false,bool Euchre=false);
public sealed record GuestPresence(string GuestId,string Name,int Seat,bool Connected,CueStyle Cue=CueStyle.Maple);
public sealed record ShotClockFrame(int SecondsLeft,int PlayerOneTimeouts,int PlayerTwoTimeouts,int? LastTimedOutSeat,bool Running);
public sealed record AimFrame(int Seat,double Angle,double Speed,double Elevation,CueStyle Cue);

public static class TableWire
{
    public const string Protocol="poolshark.v4";
    public static TableFrame Capture(Match match,long seq) => new(seq,match.Table.Tick,match.Table.Active,
        match.NeedsPlacement,match.Aborted,match.CanCallEight,match.State,match.LastRuling?.Foul,
        CaptureBalls(match.Table), Options:match.Options,Sunk:match.Table.Sunk.ToArray(),PoolShotId:match.Table.ShotId);
    public static BallFrame[] CaptureBalls(Practice table)=>table.Balls.Select(b=>new BallFrame(b.Id,b.Position.X,b.Position.Y,b.Pocketed,
            b.Orientation.X,b.Orientation.Y,b.Orientation.Z,b.Orientation.W)).ToArray();
}









