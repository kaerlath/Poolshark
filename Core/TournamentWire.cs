namespace Poolshark.Core;

public enum Elimination { Single, Double }
public sealed record TournamentRequest(string Name,string? Title=null,int Size=4,Elimination Format=Elimination.Single,MatchOptions Options=default,bool SupportsDarts=false,bool SupportsBowling=false,bool SupportsPoker=false,bool SupportsPool26=false,bool SupportsCards29=false,bool SupportsBowling33=false);
public sealed record TournamentTicket(string Code,string Token,bool Organizer,bool Darts=false,bool Bowling=false,bool Poker=false,bool Pool26=false,bool Cards29=false,bool Bowling33=false);
public sealed record TournamentListing(string Code,string Title,int Entrants,int Size,Elimination Format,string Game,bool Started,bool Finished,bool Poker=false);
public sealed record BracketMatch(int Number,string Label,string Left,string Right,string? Table,string? Winner,bool Complete);
public sealed record TournamentView(TournamentListing Summary,string[] Players,BracketMatch[] Matches,string? Champion,GuestTicket? Seat=null,bool Cancelled=false);
