using Dalamud.Configuration;
using Poolshark.Core;
using SharedDice;

namespace Poolshark;

public sealed class PoolsharkConfig : IPluginConfiguration
{
    public int Version { get; set; }=1;
    public string[] SavedDrills { get; set; }=[];
    public CueStyle Cue { get; set; }
    public TableStyle PracticeTable { get; set; }
    public bool PracticeGuides { get; set; }=true;
    public GuideMode? PracticeAimGuide { get; set; }
    public bool PokerTurnAlarm { get; set; }
    public bool SingleDieSound { get; set; }
    public bool MultipleDiceSound { get; set; }
    public bool PokerShuffleSound { get; set; }
    public bool PokerDealSound { get; set; }
    public BallType BowlingBall {get;set;}
    public BowlSkin BowlingSkin {get;set;}=BowlSkin.Sapphire;
    public LaneStyle BowlingLaneStyle {get;set;}
    public bool BowlingSounds {get;set;}
    public bool LeftBowl {get;set;}
    public bool PoolImpactSounds { get; set; }
    public float DartSensitivity { get; set; }=1;
    public string CustomRelay { get; set; }="";
    // These legacy serialized names now store the shared appearance for every dice game.
    public int FiveDiceSkin { get; set; }
    public int FiveDiceFelt { get; set; }
    public PipEffect DicePipEffect { get; set; }
    public TextureEffect DiceTextureEffect { get; set; }
    public List<SavedTournament> TournamentAccess { get; set; }=[];
}

public sealed record SavedTournament(string Relay,TournamentTicket Ticket);

