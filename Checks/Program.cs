using System.Diagnostics;
using System.Text.Json;
using Poolshark.Core;

if(args is ["relay",var address,var admin]) { await RelayChecks.Run(address,admin); return; }
if(args is ["cards"]){CardChecks.Run();return;}
if(args is ["pool-playthrough"]) { PoolUpgradeChecks.PlayThrough(); return; }
if(args is ["pool-upgrade"])
{
    PhysicsUpgradeChecks.Run();
    GuideUpgradeChecks.Run();
    PoolUpgradeChecks.Run();
    PoolPlaybackChecks.Run();
    await PartyRoomChecks.Run();
    return;
}
if(args is ["room"]) { await RoomChecks.Run(); return; }
if(args is ["tournament"]) { TournamentChecks.Run(); return; }
if(args is ["computer"]) { ComputerChecks.Run(); return; }
if(args is ["arcade-computer"]) { ArcadeComputerChecks.Run(); return; }
if(args is ["bowling"]) { BowlingChecks.Run(); return; }
if(args is ["darts"]) { DartChecks.Run(); return; }
if(args is ["poker-tournament"]) { PokerTournamentChecks.Run(); return; }
if(args is ["wyrm-adventure"]) { WyrmAdventureChecks.Run(); return; }
if(args is ["classics"]) { ClassicGamesChecks.Run(); return; }
if(args is ["airship-trivia"]) { AirshipTriviaChecks.Run(); return; }
if(args is ["board-games"]) { await BoardGameChecks.Run(); return; }
if(args is ["poker"]) { await PokerChecks.Run(); return; }
if(args is ["online-bowling"]) { await OnlineBowlingChecks.Run(); return; }
if(args is ["online-darts"]) { await OnlineDartChecks.Run(); return; }
PoolPlaybackChecks.Run();

static void Require(bool condition,string msg)
{
    if(!condition) throw new Exception(msg);
}
static V Vec(JsonElement row,string key)
{
    var v=row.GetProperty(key);
    return new(v[0].GetDouble(),v[1].GetDouble(),v[2].GetDouble());
}
static double[] Flat(params V[] vs) => vs.SelectMany(v=>new[]{v.X,v.Y,v.Z}).ToArray();
static Ball Loaded(V p,V v,V w)
{
    // Via friend assembly so fixtures can check individual ported algorithms.
    return new Ball(0,p) { Velocity=v, Spin=w };
}
using var fixtures=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"oracle.json")));
var physics=new Physics();
int passed=0;
double maxError=0;
foreach(var row in fixtures.RootElement.EnumerateArray())
{
    var kind=row.GetProperty("kind").GetString();
    double[] actual;
    switch(kind)
    {
        case "strike":
            var strike=physics.Strike(row.GetProperty("angle").GetDouble(),row.GetProperty("power").GetDouble(),Vec(row,"offset"),row.TryGetProperty("elevation",out var lift)?lift.GetDouble():0);
            actual=Flat(strike.v,strike.w); break;
        case "rail":
            var rail=physics.Rail(Vec(row,"v"),Vec(row,"w"),row.GetProperty("angle").GetDouble());
            actual=Flat(rail.v,rail.w); break;
        case "cloth":
            var b=Loaded(default,Vec(row,"v"),Vec(row,"w"));
            for(int t=0;t<row.GetProperty("steps").GetInt32() && b.Moving;t++)
            {
                physics.Cloth(b,Practice.StepSeconds);
                b.Position=b.Position.Round32; b.Velocity=b.Velocity.Round32; b.Spin=b.Spin.Round32;
            }
            actual=Flat(b.Position,b.Velocity,b.Spin); break;
        case "impact":
            var a=Loaded(default,Vec(row,"v"),Vec(row,"w"));
            var objectBall=new Ball(1,Vec(row,"n")*(2*Practice.Radius));
            physics.Impact(a,objectBall,Vec(row,"n"));
            actual=Flat(a.Velocity,a.Spin,objectBall.Velocity,objectBall.Spin); break;
        default: throw new Exception("Unknown fixture "+kind);
    }
    int index=0;
    foreach(var expected in row.GetProperty("expected").EnumerateArray())
    {
        // Spent sidespin now stops at zero instead of alternating sign every step.
        double referenceValue=expected.GetDouble();
        if(kind=="cloth"&&index==8&&Math.Abs(referenceValue)<.01)referenceValue=0;
        var error=Math.Abs(actual[index]-referenceValue);
        maxError=Math.Max(maxError,error);
        Require(error<2e-6,$"{kind} #{passed} component {index}: {actual[index]:G17} != {expected.GetDouble():G17}");
        index++;
    }
    passed++;
}
Console.WriteLine($"PASS {passed} upstream physics fixtures, maximum component delta {maxError:G3}");

static double Energy(Ball b) => .5*.17*b.Velocity.Dot(b.Velocity)
    + .2*.17*Practice.Radius*Practice.Radius*b.Spin.Dot(b.Spin);
for(int i=0;i<600;i++)
{
    // Vary incident direction and both balls' spin, including high-slip contacts.
    double incident=.05+(i%31)*.16;
    var a=Loaded(default,new(incident,Math.Sin(i)*2),new(Math.Cos(i)*100,Math.Sin(i)*100,Math.Cos(3*i)*140));
    var b=Loaded(new(2*Practice.Radius,0),new(-.12,Math.Cos(i)*1.5),new(35,-40,Math.Sin(3*i)*125));
    var initial=Energy(a)+Energy(b);
    var momentum=a.Velocity+b.Velocity;
    Require(physics.Impact(a,b,new(1,0)),"approaching collision");
    Require(Energy(a)+Energy(b)<=initial+1e-12,"contact cannot add total kinetic energy");
    Require(((a.Velocity+b.Velocity)-momentum).Length<1e-12,"linear momentum");
}
var striker=Loaded(default,new(.3,0),default);
var receiver=new Ball(1,new(2*Practice.Radius,0));
Require(physics.Impact(striker,receiver,new(1,0)),"soft head-on impact");
Require(Math.Abs(receiver.Velocity.X-.3*.9625)<1e-13,"equal-mass head-on transfer");
Require(!physics.Impact(striker,receiver,new(1,0)),"a separating pair must not receive another impulse");
var diameter=2*Practice.Radius;
Require(Practice.FirstContact(new(.06,.03),new(.04,.03),out var impactTime,out var impactNormal),"swept glancing contact");
Require(impactTime is >0 and <1 && Math.Abs(impactNormal.Y-.03/diameter)<1e-12,"first-contact normal");
Console.WriteLine("PASS 600 collision energy and momentum checks, soft transfer, separation, and swept glancing contact");

var table=new Practice();
Require(Practice.Width==2*Practice.Height && Math.Abs(2*Practice.Radius/Practice.Width-.0225)<1e-15,"proportions");
Require(table.Balls.Count==16 && table.Balls.Select(b=>b.Id).Distinct().Count()==16,"rack identity");
Require(table.Guide(0).Target?.Id==table.Balls[1].Id,"aim guide must hit the rack apex");
Require(!table.PlaceCue(table.Balls[1].Position) && !table.PlaceCue(new(double.NaN,0)),"cue location validation");
Require(!table.Shoot(double.NaN,1,default) && !table.Shoot(0,1,new(.451,0)),"shot validation");

static string Break(Practice t,double angle,double speed,V spin)
{
    t.Rack(seed:179);
    Require(t.Shoot(angle,speed,spin),"break accepted");
    Require(!t.Shoot(0,2,default) && !t.PlaceCue(new(.3,.3)),"no mutation while active");
    while(t.Active) t.Step();
    Require(!t.TimedOut,$"shot did not settle at angle {angle}");
    foreach(var b in t.Balls)
    {
        Require(double.IsFinite(b.Position.X) && double.IsFinite(b.Position.Y) && !b.Moving,"finite settled board");
        if(!b.Pocketed)
            Require(t.OnPlayingSurface(b.Position),"board bounds including pocket shelves");
    }
    return string.Join("|",t.Balls.Select(b=>FormattableString.Invariant($"{b.Id},{b.Pocketed},{b.Position.X:R},{b.Position.Y:R}")));
}
table.Rack();
Require(table.PlaceCue(new(Practice.Width/2-.24,.041)) && table.Shoot(0,.5,default),"side skim setup");
while(table.Active) table.Step();
Require(!table.Cue.Pocketed,"parallel side-pocket skim stays on the table");
table.Rack();
Require(table.PlaceCue(new(Practice.Width/2+.046,.28)) && table.Shoot(-Math.PI/2,1.55,default),"off-center side setup");
bool kicks=false;
while(table.Active) { table.Step(); kicks|=table.Cue.Velocity.Y>.05; }
Require(kicks && !table.Cue.Pocketed,"off-center shot hits cushion rather than dropping");
table.Rack();
Require(table.PlaceCue(new(.23,.23)) && table.Shoot(-Math.PI*3/4,1.4,default),"corner setup");
while(table.Active) table.Step();
Require(table.Cue.Pocketed,"direct corner shot still falls");
static double RollDistance(double mu)
{
    var model=new Physics(Mu:mu);
    var b=Loaded(default,new(1,0),new(0,1/Practice.Radius));
    for(int i=0;i<480*40&&b.Moving;i++) model.Cloth(b,Practice.StepSeconds);
    Require(!b.Moving,"cloth must stop a rolling ball");
    return b.Position.X;
}
double oldRoll=RollDistance(.007),newRoll=RollDistance(.014);
Require(newRoll<oldRoll*.55 && newRoll>oldRoll*.45,"more felt drag, controlled roll");
Console.WriteLine($"PASS side skim, off-center rebound, corner pot; 1 m/s cloth rollout {oldRoll:F2} m to {newRoll:F2} m");
table.Rack();
var guide=GuideCalculator.Build(table,0,3,default,0);
Require(Math.Abs((GuideCalculator.LimitedEnd(table,0)-table.Cue.Position).Length-12*Practice.Radius)<1e-9,
    "limited guide reaches exactly six ball diameters in open cloth");
var closeGuide=new Practice();
var apex=closeGuide.Balls[1].Position;
Require(closeGuide.PlaceCue(new(apex.X-.2,apex.Y)),"limited guide test cue placement");
var contact=GuideCalculator.LimitedEnd(closeGuide,0);
Require(Math.Abs((apex-contact).Length-2*Practice.Radius)<1e-9,"limited guide stops at first ball contact");
Require(closeGuide.PlaceCue(new(.15,.2))&&Math.Abs(GuideCalculator.LimitedEnd(closeGuide,Math.PI).X-Practice.Radius)<1e-9,
    "limited guide stops at a rail");
Require(new MatchOptions(Guides:true).EffectiveGuide==GuideMode.Full&&default(MatchOptions).EffectiveGuide==GuideMode.Off&&
    !new MatchOptions(AimGuide:(GuideMode)99).Valid,"legacy guide settings and enum validation");
foreach(var mode in Enum.GetValues<GuideMode>())
{
    var opts=new MatchOptions().WithGuide(mode);
    var wire=System.Text.Json.JsonSerializer.Serialize(TableWire.Capture(new Match(opts),0));
    Require(System.Text.Json.JsonSerializer.Deserialize<TableFrame>(wire)!.Options.EffectiveGuide==mode,"guide mode survives relay serialization");
}
Require(guide.Contact.HasValue && guide.ObjectEnd.HasValue && guide.CuePath.Length>2,"practice guide first contact and object direction");
Require(!table.Active && table.Events.Count==0 && table.Cue.Position==new V(Practice.Width/4,Practice.Height/2),"guide must not mutate live board");
var left=GuideCalculator.Build(table,0,1.7,new(.36,0),.9);
var right=GuideCalculator.Build(table,0,1.7,new(-.36,0),.9);
Require(left.CuePath.Length>2 && right.CuePath.Length>2 &&
    Math.Abs(left.CuePath[^1].Y-Practice.Height/2)>.018 &&
    Math.Abs(left.CuePath[^1].Y+right.CuePath[^1].Y-Practice.Height)<1e-8,"opposite English curves in opposite directions");
Require(!table.Shoot(0,1,default,double.NaN) && !table.Shoot(0,1,default,1.2),"elevation validation");
Require(table.Shoot(0,1.7,new(.36,0),.9),"elevated practice shot accepted");
bool bent=false;
while(table.Active) { table.Step(); bent|=Math.Abs(table.Cue.Position.Y-Practice.Height/2)>.018; }
Require(bent,"elevated practice shot actually curves");
Console.WriteLine("PASS first-contact guide, non-mutating preview, opposite elevated curve, elevation validation and live swerve");
var reference=Break(table,0,5,default);
Require(table.Balls[1].Position.X!=Practice.Width*.75,"break transferred motion");
Require(reference==Break(new Practice(),0,5,default),"same-process deterministic break");
table.Rack();
Require(table.PlaceCue(new(Practice.Width/2,.3)),"legal placement");
Require(table.Shoot(-Math.PI/2,1.5,default),"scratch test shot");
while(table.Active) table.Step();
Require(table.Cue.Pocketed && !table.Shoot(0,1,default) && table.PlaceCue(new(.4,.4)) && !table.Cue.Pocketed,"side pocket scratch and replacement");
table.Rack();
Require(table.Shoot(Math.PI,2,default),"rail shot");
bool rebound=false;
while(table.Active) { table.Step(); rebound|=table.Cue.Velocity.X>.05; }
Require(rebound && !table.Cue.Pocketed,"short rail rebound");
Console.WriteLine("PASS practice rack, geometry, aiming, input validation, break/replay, rail and scratch");

table.Rack();
Require(table.Shoot(Math.PI/4,1,default),"rotation shot");
for(int i=0;i<250;i++) table.Step();
var orientation=table.Cue.Orientation;
Require(orientation!=System.Numerics.Quaternion.Identity && Math.Abs(orientation.Length()-1)<2e-6,
    "surface orientation follows spin and stays normalized");
while(table.Active) table.Step();
orientation=table.Cue.Orientation;
table.Step();
Require(orientation==table.Cue.Orientation,"surface stops rotating when the ball settles");
Require(table.PlaceCue(new(.4,.4)) && table.Cue.Orientation==System.Numerics.Quaternion.Identity,
    "cue replacement resets surface orientation");
Console.WriteLine("PASS visual rotation advances, settles, and resets");

static ShotEvent Hit(int ball,int other=0) => new(1,ShotEventKind.Contact,ball,other);
static ShotEvent Rail(int ball) => new(2,ShotEventKind.Cushion,ball);
static ShotEvent Pot(int ball) => new(3,ShotEventKind.Pocket,ball);
var rack=Enumerable.Range(1,15).ToHashSet();
var open=new EightBallState(EightBallPhase.OpenTable,0,BallGroup.Open);
var assigned=new EightBallState(EightBallPhase.Assigned,0,BallGroup.Solids);
foreach(var level in Enum.GetValues<Skill>())
foreach(bool doubles in new[]{false,true})
foreach(int firstId in rack)
{
    var opts=new MatchOptions(Game:GameKind.EightBall,Skill:level,Doubles:doubles);
    foreach(var shot in new ShotEvent[][] {
        [Hit(firstId),Rail(2),Rail(3),Rail(4),Rail(5)],
        [Hit(firstId),Pot(12)] })
    {
        var ruling=PoolVariants.Resolve(opts,EightBallState.New,rack,shot);
        Require(ruling.Foul==Foul.None && !ruling.State.BallInHand && ruling.State.Phase==EightBallPhase.OpenTable,
            $"8-ball break may hit {firstId} first ({level}, doubles={doubles})");
    }
}
Console.WriteLine("PASS any first ball on legal 8-ball breaks across all skill levels and doubles");
Require(EightBall.Resolve(EightBallState.New,rack,[Hit(13)],skill:Skill.Slop).Foul==Foul.None,"Slop allows a dry break with contact");
var legalBreak=EightBall.Resolve(EightBallState.New,rack,[Hit(1),Rail(1),Rail(2),Rail(3),Rail(4)]);
Require(legalBreak is { Foul:Foul.None,State:{ Phase:EightBallPhase.OpenTable,Shooter:1 } },"four distinct rails legal on break");
Require(EightBall.Resolve(EightBallState.New,rack,[Hit(1),Rail(1),Rail(1),Rail(1),Rail(1)],skill:Skill.CallEightPocket).Foul==Foul.IllegalBreak,"duplicate rails do not count");
Require(EightBall.Resolve(EightBallState.New,rack,[Hit(1),Pot(8)]).RespotEight,"eight respots on break");
Require(EightBall.Resolve(open,rack,[Hit(11),Pot(11)]).State.SeatZero==BallGroup.Stripes,"group assignment");
Require(EightBall.Resolve(open with {Shooter=1},rack,[Hit(2),Pot(2)]).State is { SeatZero:BallGroup.Stripes,Shooter:1 },"other seat gets opposite group");
Require(EightBall.Resolve(open,rack,[Hit(11),Pot(11),Pot(1)]).State.Group==BallGroup.Open,"mixed pots keep table open");
Require(EightBall.Resolve(open,rack,[Rail(0),Hit(11)]).Foul==Foul.NoRailOrPocket,"pre-contact rail does not count");
Require(EightBall.Resolve(assigned,rack,[Hit(11),Rail(11)]).Foul==Foul.WrongFirstBall,"wrong group first");
Require(EightBall.Resolve(assigned,rack,[Hit(1),Pot(0)]).State is { Shooter:1,BallInHand:true },"scratch changes seat and grants placement");
Require(EightBall.Resolve(assigned,rack,[Hit(1),Pot(1),Pot(8)],8).State.Winner==1,"early eight loses");
HashSet<int> endgame=[8,9,11];
Require(EightBall.Resolve(assigned,endgame,[Hit(8),Pot(8)],8).State.Winner==0,"declared eight wins");
Require(EightBall.Resolve(assigned,endgame,[Hit(8),Pot(8)]).State.Winner==1,"undeclared eight loses");
Require(EightBall.Resolve(assigned,endgame,[Hit(8),Pot(8),Pot(0)],8).State.Winner==1,"scratch on eight loses");
foreach(var skill in Enum.GetValues<Skill>())
{
    foreach(var events in new ShotEvent[][] { [Into(0,1)], [Hit(8),Into(0,1)] })
        Require(EightBall.Resolve(assigned,endgame,events,8,0,skill) is
            { Foul:Foul.Scratch, State:{ Phase:EightBallPhase.Finished,BallInHand:false,Winner:1 } },
            $"cue-only scratch while on the eight loses the rack ({skill})");
    Require(EightBall.Resolve(assigned,new HashSet<int>{7,8,15},[Hit(7),Into(7,0),Into(0,1)],7,0,skill) is
        { Foul:Foul.Scratch,State:{ Phase:EightBallPhase.Assigned,Shooter:1,BallInHand:true,Winner:null } },
        $"potting the last group ball and scratching on the same shot still grants ball in hand ({skill})");
    Require(EightBall.Resolve(assigned,endgame,[Hit(8),Into(0,1),Into(8,0)],8,0,skill) is
        { Foul:Foul.Scratch, State:{ Phase:EightBallPhase.Finished,Winner:1 } },
        $"pocketing both the cue and the eight loses the rack ({skill})");
}

static ShotEvent Into(int ball,int pocket) => new(3,ShotEventKind.Pocket,ball,pocket);
Require(EightBall.Resolve(assigned,rack,[Hit(1),Into(1,2)],1,3,Skill.CallBallAndPocket).State
    is {Shooter:1,BallInHand:false},"missed pocket passes turn, not a foul");
Require(EightBall.Resolve(assigned,rack,[Hit(1),Into(2,3)],1,3,Skill.CallBallAndPocket).State.Shooter==1,"different ball in correct pocket misses");
Require(EightBall.Resolve(assigned,rack,[Hit(1),Into(1,3),Into(11,4)],1,3,Skill.CallBallAndPocket).State.Shooter==0,"right ball and pocket keeps turn");
Require(EightBall.Resolve(open,rack,[Hit(2),Into(2,2),Into(11,3)],2,2,Skill.CallBallAndPocket).State.SeatZero==BallGroup.Solids,"open table uses called group");
Require(EightBall.Resolve(assigned,endgame,[Hit(8),Into(8,0)],8,0,Skill.CallEightPocket).State.Winner==0,"called eight correctly pocketed");
Require(EightBall.Resolve(assigned,endgame,[Hit(8),Into(8,4)],8,0,Skill.CallEightPocket).State.Winner==1,"eight in wrong pocket loses");
Require(EightBall.Resolve(assigned,endgame,[Hit(8),Into(8,4)],null,null,Skill.Slop).State.Winner==0,"slop eight needs no call");

HashSet<int> nineBefore=[1,2,9];
Require(NineBall.Resolve(open,nineBefore,[Hit(2),Into(9,5)]).RespotNine,"wrong first contact spots the nine");
Require(NineBall.Resolve(open,nineBefore,[Hit(1),Into(9,1)]).State.Winner==0,"legal combination on nine wins");
Require(NineBall.Resolve(open,nineBefore,[Hit(1),Into(2,3)]).State.Shooter==0,"any legal pot keeps nine-ball turn");
Require(NineBall.Resolve(open,nineBefore,[Hit(1),Into(9,2),Into(0,1)]).State.BallInHand,"scratch grants ball in hand");
Require(NineBall.Resolve(EightBallState.New,nineBefore,[Hit(1),Rail(1)]).Foul==Foul.IllegalBreak,"short dry break is foul");
var pushState=NineBall.Resolve(EightBallState.New,nineBefore,[Hit(1),Into(2,0)]).State;
Require(pushState.PushAvailable && NineBall.Resolve(pushState,nineBefore,[Into(9,0)],true) is
    {RespotNine:true,State:{PushDecision:true,Shooter:1}},"push-out offers shot and spots nine");
Require(NineBall.Resolve(open with {FoulsZero=2},nineBefore,[Into(0,0)]).State.Winner==1,"three consecutive nine-ball fouls lose");
var nineMatch=new Match(new(GameKind.NineBall));
Require(nineMatch.Table.Balls.Count==10 && nineMatch.Table.Balls.Single(b=>b.Id==9).Position.X==Practice.Width*.75,
    "9 on foot spot in diamond");
Require(nineMatch.NeedsPlacement && !nineMatch.PlaceCue(new(.8,.4)) && nineMatch.PlaceCue(new(.55,.4)),"break cue placement behind head string");
var captured=TableWire.Capture(nineMatch,5);
var mirror=new Practice();
mirror.ShowFrame(captured);
Require(captured.Options.Game==GameKind.NineBall && mirror.Balls.Count==10,"wire frame and mirror support nine-ball");
var tray=new Practice();
tray.Balls.Single(b=>b.Id==9).Position=new(Practice.Width/2,.017);
tray.Balls.Single(b=>b.Id==9).Velocity=new(0,-.5);
Require(tray.Shoot(Math.PI,.15,default),"tray physical test");
while(tray.Active) tray.Step();
Require(tray.Events.Any(e=>e is {Kind:ShotEventKind.Pocket,Ball:9,Other:1}) && tray.Sunk.SequenceEqual(new[]{9}),
    "physical pocket ID and chronological tray");
Require(tray.Respot(9) && !tray.Sunk.Contains(9),"spotted balls leave tray");
Console.WriteLine("PASS eight-ball skill levels, nine-ball rules and rack, wire options, numbered pocket and ball return");
var dryFree=EightBall.Resolve(EightBallState.New,rack,[Hit(1),Rail(1)],skill:Skill.CallBallAndPocket);
Require(dryFree is {Foul:Foul.None,State:{Shooter:1,BallInHand:false}},"dry free break passes with no ball in hand");
Require(EightBall.Resolve(EightBallState.New,rack,[],skill:Skill.CallBallAndPocket) is
    {Foul:Foul.None,State:{Shooter:1,BallInHand:false}},"no-contact free break passes without a foul");
Require(EightBall.Resolve(EightBallState.New,rack,[Pot(0)],skill:Skill.CallBallAndPocket) is
    {Foul:Foul.Scratch,State:{Shooter:1,BallInHand:true}},"scratch on free break still grants placement");
Require(EightBall.Resolve(EightBallState.New,rack,[Hit(1),Into(1,2)],skill:Skill.CallBallAndPocket).State.Shooter==0,
    "no call required to keep shooting on a break pot");
var timedOptions=new MatchOptions(GameKind.EightBall,Skill.CallBallAndPocket,TableStyle.ArtDeco,true,60);
Require(timedOptions.Valid && !(timedOptions with {ShotClockSeconds=90}).Valid,"clock settings validated");
var timed=new Match(timedOptions);
Require(!timed.AdvanceClock(59) && timed.TimeLeft==1 && timed.State.Shooter==0,"clock counts elapsed time");
Require(timed.AdvanceClock(1) && timed.State.Shooter==1 && timed.Timeouts(0)==1 && !timed.NeedsPlacement,"timeout passes, not ball in hand");
Require(timed.Shoot(0,.5,default,false),"accepted break");
Require(!timed.AdvanceClock(300),"clock pauses while balls roll");
while(timed.Table.Active) timed.Step();
Require(timed.TimeLeft==60 && timed.State.Shooter==0,"next shot gets a fresh minute");
timed.Rack();
for(int i=0;i<3&&timed.State.Phase!=EightBallPhase.Finished;i++)
{
    timed.AdvanceClock(60);
    if(timed.State.Phase!=EightBallPhase.Finished) timed.AdvanceClock(60);
}
Require(timed.State.Winner==1 && timed.Timeouts(0)==3 && timed.Timeouts(1)==2,"three consecutive timeouts by one seat lose the rack");
timed.Rack();
timed.AdvanceClock(60);
timed.AdvanceClock(60);
Require(timed.Timeouts(0)==1 && timed.State.Shooter==0 && timed.Shoot(0,.5,default,false) && timed.Timeouts(0)==0,
    "accepted shot resets that player's timeout streak");
var placementClock=new Match(new(GameKind.NineBall,ShotClockSeconds:60));
placementClock.AdvanceClock(20);
Require(placementClock.PlaceCue(new(.5,.5)) && placementClock.TimeLeft==40,"placing the cue does not restart clock");
Require(TableWire.Capture(timed,0).Options.Guides,"guide setting serialized with immutable room options");
Console.WriteLine("PASS call-every-ball free break and scratch, 60-second clock, pause, shot reset, timeout streak, room guides");
var match=new Match();
Require(!match.PlaceCue(new(.5,.4)) && match.Shoot(-Math.PI/2,1,default,false),"start local match with an uneditable break");
while(match.Table.Active) match.Step();
Require(match.LastRuling?.Foul==Foul.NoContact && match.NeedsPlacement && match.State.Shooter==1 && !match.CanShoot,"real miss drives seat and ball-in-hand");
Require(match.PlaceCue(new(.55,Practice.Height/2)) && match.CanShoot,"valid placement unlocks next shot");
Require(match.Shoot(0,4.8,default,false),"next seat shoots");
while(match.Table.Active) match.Step();
Require(match.Table.Events.Any(e=>e.Kind==ShotEventKind.Contact && (e.Ball==0||e.Other==0)),"physics records real cue contacts");
Require(match.Table.Events.Zip(match.Table.Events.Skip(1)).All(p=>p.First.Tick<=p.Second.Tick),"nondecreasing outcome ticks");
var eight=match.Table.Balls.Single(b=>b.Id==8);
eight.Pocketed=true;
Require(match.Table.RespotEight() && !eight.Pocketed,"respot places eight on cloth");
match.Rack();
Require(match.LastRuling is null && !match.NeedsPlacement && match.Table.Events.Count==0,"rerack resets match and event history");
Console.WriteLine("PASS 13 eight-ball rule scenarios and local match transitions with physics events");
for(int i=0;i<5;i++) Break(table,0,5,default);
var samples=new List<double>();
var ticks=new List<int>();
var batch=new List<double>();
for(int i=0;i<32;i++)
{
    table.Rack();
    Require(table.Shoot((i%8-3)*.004,4.3+(i%4)*.2,new((i%3-1)*.14,(i%5-2)*.07)),"bench shot");
    int steps=0;
    long start=Stopwatch.GetTimestamp();
    while(table.Active)
    {
        long frame=Stopwatch.GetTimestamp();
        for(int j=0;j<8 && table.Active;j++) { table.Step(); steps++; }
        batch.Add(Stopwatch.GetElapsedTime(frame).TotalMilliseconds);
    }
    samples.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
    ticks.Add(steps);
    Require(!table.TimedOut,"benchmark shot timed out");
}
samples.Sort(); batch.Sort(); ticks.Sort();
Console.WriteLine($"BENCH {samples.Count} varied breaks, physics only, median {samples[15]:F3} ms, p95 {samples[30]:F3} ms, max {samples[^1]:F3} ms");
Console.WriteLine($"BENCH up to 8 ticks per 60 Hz frame: p95 {batch[(int)(batch.Count*.95)]:F4} ms, max {batch[^1]:F4} ms; shot range {ticks[0]}–{ticks[^1]} ticks");

















