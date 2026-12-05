using Poolshark.Core;

enum SeatRelease { Missing, Busy, Released, PrivateRoom }
sealed record AdminSeat(int Seat,string? Name,bool Claimed,bool Connected);
sealed record AdminTable(string Code,string Title,bool Public,MatchOptions Options,string Phase,bool BallInMotion,
    AdminSeat[] Players,int Spectators);
enum OwnerClosure { Missing, Denied, Closed }
