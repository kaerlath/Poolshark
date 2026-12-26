using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow(PoolsharkConfig settings,Action saveSettings,Func<string> characterLabel,PoolFonts fonts,Dalamud.Plugin.Services.ITextureProvider textures,string assetDirectory) : IDisposable
{
    private readonly Practice practice = new();
    private readonly Match match = new(new(AimGuide:GuideMode.Limited));
    private bool matchMode, localStarted;
    private int localRack;
    private long lastUiClock=Environment.TickCount64;
    private int shownShooter=-1;
    private float fineDegrees;
    private double fineOrigin;
    private readonly OnlineTable online=new();
    private readonly Practice mirror=new();
    private bool onlineMode, showConnect;
    private string url=DefaultRelay, room="", token="";
    private readonly LobbyClient lobby=new();
    private string guestName="", title="Practice table", lobbyStatus="", pendingUrl="";
    private string? selectedPublicTable;
    private LobbyTable[] listings=[];
    private Task<LobbyTable[]>? refreshing;
    private Task<GuestTicket>? joining;
    private readonly SeatHistory seats=new();
    private SavedSeat? pendingSeatCheck,endTarget;
    private long nextReconnect;
    private int reconnectAttempts;
    private readonly List<SavedSeat> watchTickets=[];
    private int lastObservedSeat=-2;
    private SavedSeat? OwnedTable=>online.Owner&&room.Length!=0?new(url,room,token,online.Seat,true):seats.Find(url,room) is {Owner:true} owned?owned:null;
    private Task? ending;
    private bool showEnd;
    private string endNotice="";
    private bool lobbyOpened;
    private long shownSeq=-1;
    private Practice game => onlineMode?mirror:matchMode?match.Table:practice;
    private TableFrame? frame => online.Frame;
    private static int ShooterSeat(TableFrame f)=>f.Session?.ShooterSeat??f.State.Shooter;
    private bool MyTurn => online.Connected && frame is { } f && online.Seat==ShooterSeat(f) &&
        f.Session?.WaitingForPlayers!=true && !f.Moving;
    private bool ClockReady => Options.ShotClockSeconds==0 || frame?.Clock?.Running==true;
    private bool CanPlace => !PoolReplaying&&!EditingLayout&&(onlineMode?MyTurn && ClockReady && frame?.NeedsPlacement==true:!matchMode||localStarted&&!ComputerTurn&&match.NeedsPlacement);
    private bool CanShoot => !PoolReplaying&&!EditingLayout&&(onlineMode?MyTurn && ClockReady && frame is { NeedsPlacement:false,Aborted:false } f &&
        f.State.Phase!=EightBallPhase.Finished:!matchMode||localStarted&&!ComputerTurn&&match.CanShoot);
    private MatchOptions createOptions=new(AimGuide:GuideMode.Limited);
    private MatchOptions Options => onlineMode?frame?.Options??default:matchMode?match.Options:default;
    private EightBallState RulesState => onlineMode?frame?.State??default:match.State;
    private bool IsMatch => onlineMode||matchMode;
    private bool OnEight => onlineMode?frame?.CanCallEight==true:match.CanCallEight;
    private bool NeedsCall => IsMatch && !RulesState.PushDecision &&
        RulesState.Phase is not (EightBallPhase.Break or EightBallPhase.Finished) &&
        (Options.Game==GameKind.TenBall&&!push || Options.Game==GameKind.EightBall&&(Options.Skill==Skill.CallBallAndPocket||Options.Skill==Skill.CallEightPocket&&OnEight));
    private bool ShootReady => CanShoot && (!IsMatch || !RulesState.PushDecision) &&
        (!NeedsCall || (callPocket>=0&&(OnEight||callBall>0)));
    private int callBall=-1,callPocket=-1;
    private bool push, waitingForShot;
    private static readonly string[] PocketNames=["Top left","Top side","Top right","Bottom left","Bottom side","Bottom right"];
    public void Dispose() { CancelComputerTurn(); online.Dispose(); lobby.Dispose(); fonts.Dispose(); }
    private bool open, locked, placing;
    private double angle, carry;
    private float elevation;
    private double Elevation => elevation*Math.PI/180;
    private long nextAim, nextPreview;
    private GuideProjection? preview;
    private (double Angle,float Power,float X,float Y,float Elevation,int Tick,int Rack,GuideMode Guide) previewKey;
    private int layoutChange,seenRejection;
    private double ShotSpeed => .05+4.95*power/100;
    private GuideMode ActiveGuide=>IsMatch?Options.EffectiveGuide:settings.PracticeAimGuide??(settings.PracticeGuides?GuideMode.Full:GuideMode.Off);
    private TableStyle Surface => IsMatch?Options.Table:settings.PracticeTable;
    private readonly float[] pocketFade = new float[16];
    private float power = 60, spinX, spinY;
    private const uint Gold=0xFF79C9E8, Ivory=0xFFDFE8EA, Mint=0xFFBDE4CB;
    private static readonly uint[] Colors =
        [0xffe4eee9,0xff31c5f5,0xffa85d27,0xff3939dc,0xff782a66,0xff2a78f5,0xff417b27,0xff332556,0xff262423];

    private readonly HelpWindow help=new();
    public void Toggle() => open=!open;
    public void OpenHelp() { open=true; help.Visible=true; }
    public void RequestEndTable()
    {
        open=true;
        if(ending is not null) return;
        if(!onlineMode || OwnedTable is not { } owned)
        { endNotice="Only the creator can end the current online table."; return; }
        endTarget=owned;
        showEnd=true;
    }
    public void Open() => open=true;

    public void Draw()
    {
        using var bodyFont=fonts.Body?.Push();
        long stamp=Environment.TickCount64;
        double elapsed=(stamp-lastUiClock)/1000d;
        lastUiClock=stamp;
        if(!PoolReplaying&&!bowlingMode&&!dartsMode&&!onlineMode && matchMode && localStarted && (!ComputerMatch||open))
        {
            int expired=match.State.Shooter;
            if(match.AdvanceClock(elapsed))
            {
                CancelComputerTurn();
                LocalNote($"{LocalPlayer(expired)} ran out of time.");
                EndLocalTurn(); ResetAim();
            }
        }
        help.Draw(fonts);
        DrawBoardTurnReminders(stamp);
        TickPokerTurnAlarm(stamp);
        TickReconnect(stamp);
        if(!open) { CancelDartGesture(); if(computerJob is not null||computerAim is not null) CancelComputerTurn(); return; }
        PollLobby();
        if(pendingSeatCheck is { } candidate && online.Seat!=-2)
        { seats.Remember(candidate with {Seat=online.Seat,Owner=online.Owner}); pendingSeatCheck=null; }
        if(online.TakeRedirect() is { } moved)
        {
            if(seats.Find(url,room)?.Token==token) seats.Forget(url,room);
            ConnectSeat(new(url,moved.Code,moved.Token,moved.Seat),true);
        }
        TrackRole();
        if(onlineMode && seenRejection!=online.Rejected) {seenRejection=online.Rejected;waitingForShot=false;}
        if(onlineMode && waitingForShot && !online.Connected) waitingForShot=false;
        var io=ImGui.GetIO();
        if(onlineMode && frame is { } latest && latest.Seq!=shownSeq)
        {
            shownSeq=latest.Seq;
            if(shownShooter!=ShooterSeat(latest)) {shownShooter=ShooterSeat(latest);ResetAim();}
            if(waitingForShot && (latest.Moving||latest.PoolShotId>mirror.ShotId)) { ResetShot(); waitingForShot=false; }
            mirror.ShowFrame(latest);
            if(!CanPlace) placing=false;
            if(!NeedsCall && !latest.Moving) { callBall=callPocket=-1; }
        }
        carry+=Math.Clamp(io.DeltaTime,0,.1f);
        while(carry>=Practice.StepSeconds)
        {
            if(!onlineMode)
            {
                RecordLocalPoolSample(game);
                if(matchMode)
                {
                    bool moving=match.Table.Active; int shotBy=match.State.Shooter;
                    match.Step();
                    if(moving&&!match.Table.Active)
                    {
                        var pots=match.Table.Events.Where(e=>e.Kind==ShotEventKind.Pocket&&e.Ball!=0).Select(e=>e.Ball).ToArray();
                        if(pots.Length>0) LocalNote($"{LocalPlayer(shotBy)} pocketed {string.Join(", ",pots)}.");
                        if(match.LastRuling?.Foul is { } foul && foul!=Foul.None) LocalNote($"{LocalPlayer(shotBy)} — {FeedText.FoulLabel(foul)}.");
                        EndLocalTurn();
                    }
                }
                else
                {
                    bool wasActive=game.Active;
                    game.Step();
                    if(wasActive&&!game.Active&&!game.TimedOut) RecordPracticeStats();
                }
                RecordLocalPoolSample(game);
            }
            carry-=Practice.StepSeconds;
        }
        if(!PoolReplaying&&!bowlingMode&&!dartsMode) RunComputerTurn(stamp);

        var unit=ImGui.GetFontSize()/16;
        var view=ImGui.GetMainViewport().WorkSize;
        ImGui.SetNextWindowSize(new(MathF.Min(1320*unit,view.X*.96f),MathF.Min(795*unit,view.Y*.92f)),ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSizeConstraints(new(MathF.Min(680*unit,view.X),MathF.Min(410*unit,view.Y)),new(float.MaxValue));
        ImGui.PushStyleColor(ImGuiCol.WindowBg,CircuitInk);
        ImGui.PushStyleColor(ImGuiCol.TitleBgActive,CircuitPanel);
        ImGui.PushStyleColor(ImGuiCol.Button,CircuitPanel);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered,0xff55432a);
        ImGui.PushStyleColor(ImGuiCol.FrameBg,CircuitPanel);
        ImGui.PushStyleColor(ImGuiCol.Header,0xff413020);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered,0xff55432a);
        ImGui.PushStyleColor(ImGuiCol.Separator,CircuitEdge);
        bool shown=ImGui.Begin(VersionedWindowTitle,ref open,ImGuiWindowFlags.NoScrollbar|ImGuiWindowFlags.NoScrollWithMouse);
        try
        {
            if(!shown) return;
            DrawNavigation(unit);
            DrawConnectionRecovery();
            if(arcade){DrawEndTable();DrawArcade(unit);return;}
            if(appearanceMode){DrawEndTable();DrawAppearances(unit);return;}
            if(boardMode) { DrawBoardGames(unit); return; }
            if(pokerMode) { DrawPoker(unit); return; }
            if(bowlingMode) { DrawBowling(unit); return; }
            if(dartsMode)
            {
                DrawDarts(unit);
                return;
            }
            DrawEndTable();
            if(onlineMode && showConnect)
            {
                DrawLobby(unit);
                return;
            }
            if(onlineMode&&frame is {Board:not null} boardFrame) { DrawBoardGames(unit,boardFrame); return; }
            if(onlineMode&&frame is {Poker:not null} pokerFrame) { DrawPoker(unit,pokerFrame); return; }
            if(onlineMode&&frame is {Bowling:not null} bowlFrame)
            {
                DrawBowling(unit,bowlFrame);
                return;
            }
            if(onlineMode&&frame is {Darts:not null} dartFrame)
            {
                DrawDarts(unit,dartFrame);
                return;
            }
            if(onlineMode && frame is { Guests:not null } statusFrame) DrawSession(statusFrame);
            if(onlineMode&&frame?.Tournament==true) DrawForfeit();
            UpdatePoolPlayback(stamp);
            DrawComputerSetup();
            if(!IsMatch) DrawPracticeTools(unit);
            if(matchMode&&!onlineMode&&localStarted&&match.Options.PartyPool)DrawPoolStandings(null);
            if(matchMode && !onlineMode && !localStarted)
            {
                var current=match.Options; PickOptions(ref current);
                PickBreaker(ref current,false);
                var localTable=current.Table;
                if(ImGui.Button("Choose table · "+StyleName(localTable))) OpenTableCollection(TableDestination.Local);
                if(current!=match.Options) { match.Configure(current); localRack=0; localFeed.Clear(); ResetAim(); }
                if(ImGui.Button("Start rack"))
                {
                    match.Rack(current.Breaker(++localRack));
                    LocalNote($"New rack. {LocalPlayer(match.State.Shooter)} to break.");
                    localStarted=true; lastUiClock=Environment.TickCount64;
                }
            }
            var shotClock=CurrentShotClock();
            float controlsHeight=(138+(IsMatch&&(Options.Game==GameKind.TenBall||Options.Skill!=Skill.Slop)?32:0))*unit;
            var avail=ImGui.GetContentRegionAvail();
            bool wide=avail.X>=(IsMatch?920:725)*unit&&avail.Y>=350*unit;
            float naturalGutter=(avail.X-Math.Max(0,(avail.Y-controlsHeight-(shotClock is null?0:ClockStripHeight(unit)))/1.55f*2.82f))*.5f;
            float left=wide?Math.Clamp(naturalGutter,140*unit,188*unit):0,right=wide&&IsMatch?196*unit:0;
            Vector2 layoutStart=ImGui.GetCursorScreenPos();
            float central=avail.X-left-right;
            float scale=Math.Max(1,Math.Min(central/2.82f, (avail.Y-controlsHeight-(shotClock is null?0:ClockStripHeight(unit)))/1.55f));
            Vector2 size=new(2.82f*scale,1.55f*scale);
            float boardX=Math.Clamp((avail.X-size.X)*.5f,left,Math.Max(left,avail.X-right-size.X));
            ImGui.SetCursorPosX(ImGui.GetCursorPosX()+boardX);
            if(shotClock is { } timed)
            {
                DrawShotClock(timed,size.X,unit);
                ImGui.SetCursorPosX(ImGui.GetCursorPosX()+boardX);
            }
            var start=ImGui.GetCursorScreenPos();
            ImGui.InvisibleButton("##bed",size,ImGuiButtonFlags.MouseButtonLeft|ImGuiButtonFlags.MouseButtonRight);
            var dl=ImGui.GetWindowDrawList();
            var origin=start+new Vector2(.14f*scale);
            var far=origin+new Vector2((float)Practice.Width,(float)Practice.Height)*scale;
            Vector2 Screen(V p) => origin+new Vector2((float)p.X,(float)p.Y)*scale;
            var mouse=(io.MousePos-origin)/scale;
            bool hover=!PoolReplaying&&ImGui.IsItemHovered();
            bool ready=!game.Active&&!game.Cue.Pocketed&&!placing&&CanShoot;
            if(hover && !game.Active)
            {
                if(EditingLayout && ImGui.IsItemClicked(ImGuiMouseButton.Left)) EditPracticeBall(new(mouse.X,mouse.Y));
                else if(placing && ImGui.IsItemClicked(ImGuiMouseButton.Left))
                {
                    placing=!(onlineMode?Send("place",x:mouse.X,y:mouse.Y):matchMode?
                        match.PlaceCue(new(mouse.X,mouse.Y)):game.PlaceCue(new(mouse.X,mouse.Y)));
                    if(!placing&&!IsMatch) { layoutChange++; preview=null; }
                }
                else if(ready)
                {
                    var delta=new V(mouse.X,mouse.Y)-game.Cue.Position;
                    if(!locked && delta.Length>Practice.Radius) angle=Math.Atan2(delta.Y,delta.X);
                    if(ImGui.IsItemClicked(ImGuiMouseButton.Left)) locked=!locked;
                    if(ImGui.IsItemClicked(ImGuiMouseButton.Right)) locked=false;
                }
            }
            var palette=Palette(Surface);
            dl.PushClipRect(start,start+size,true);
            dl.AddRectFilled(start,start+size,0xff171317,11*unit);
            dl.AddRectFilled(start+new Vector2(3*unit),start+size-new Vector2(3*unit),0xff282b2c,9*unit);
            dl.AddRectFilled(start+new Vector2(5*unit),start+size-new Vector2(5*unit),palette.Rail,8*unit);
            DrawCabinet(dl,start,start+size,origin,far,unit,Surface);
            for(int i=0;i<7;i++)
            {
                var x=origin.X+(far.X-origin.X)*(i+1)/8;
                foreach(var y in new[]{(start.Y+origin.Y)/2,(far.Y+start.Y+size.Y)/2})
                    if(i!=3) Diamond(dl,new(x,y),2.5f*unit);
            }
            for(int i=1;i<4;i++)
            {
                var y=origin.Y+(far.Y-origin.Y)*i/4;
                Diamond(dl,new((start.X+origin.X)/2,y),2.5f*unit);
                Diamond(dl,new((far.X+start.X+size.X)/2,y),2.5f*unit);
            }
            var rim=new Vector2(.051f*scale);
            dl.AddRectFilled(origin-rim,far+rim,0xff224a22,5*unit);
            dl.AddRectFilledMultiColor(origin,far,palette.Top,palette.Top,palette.Bottom,palette.Bottom);
            DrawCushions(dl,origin,scale,palette.Cushion,palette.Nose,game);
            if(IsMatch && Options.RotationPool && RulesState.Phase==EightBallPhase.Break)
                dl.AddLine(Screen(new(Practice.Width/4,0)),Screen(new(Practice.Width/4,Practice.Height)),0x65CEDBC5);
            dl.AddCircleFilled(Screen(new(Practice.Width*.75,Practice.Height*.5)),1.6f*unit,0xff8eaa86);
            for(int i=0;i<Practice.Pockets.Count;i++)
            {
                var p=Screen(Practice.PocketWell(i)); float r=(float)game.WellRadius(i)*scale;
                dl.AddCircleFilled(p,r+2*unit,0xff454d47,32);
                dl.AddCircleFilled(p,r,0xff111412,32);
                dl.AddCircle(p,r*.79f,0xff292c27,32,1.5f*unit);
                if(NeedsCall && i==callPocket) dl.AddCircle(p,r+4*unit,Gold,32,2.2f*unit);
            }
            float ballRadius=(float)Practice.Radius*scale;
            var remote=!PoolReplaying&&onlineMode&&!game.Active&&!ready&&frame is { Aim: { } remoteAim } af&&!game.Cue.Pocketed&&remoteAim.Seat==ShooterSeat(af)?
                remoteAim:null;
            var bot=!PoolReplaying&&ComputerTurn&&!game.Active?computerAim:null;
            if(ready || remote is not null || bot is not null)
            {
                var cue=Screen(game.Cue.Position);
                double heading=remote?.Angle??bot?.Angle??angle;
                var direction=new Vector2((float)Math.Cos(heading),(float)Math.Sin(heading));
                double? controlledSpeed=remote?.Speed??bot?.Speed;
                float cuePower=controlledSpeed is double speedHint?(float)(100*(speedHint-.05)/4.95):power;
                double lift=remote?.Elevation??bot?.Elevation??Elevation;
                if(ready&&ActiveGuide!=GuideMode.Off)
                {
                    var key=(angle,power,spinX,spinY,elevation,game.Tick,layoutChange,ActiveGuide);
                    if(preview is null || key!=previewKey && stamp>=nextPreview)
                    {
                        previewKey=key; nextPreview=stamp+65;
                        var offset=new V(spinX,spinY).ClampSpin();
                        preview=ActiveGuide==GuideMode.Full
                            ?GuideCalculator.Build(game,angle,ShotSpeed,offset,Elevation)
                            :GuideCalculator.BuildLimited(game,angle,ShotSpeed,offset,Elevation);
                    }
                    void Trace(V[] points,uint color,float thickness)
                    {
                        for(int i=1;i<points.Length;i++)
                            dl.AddLine(Screen(points[i-1]),Screen(points[i]),color,thickness*unit);
                    }
                    Trace(preview.CuePath,locked?Gold:Mint,1.35f);
                    if(ActiveGuide==GuideMode.Full)
                    {
                        if(preview.Contact is V contact)dl.AddCircle(Screen(contact),ballRadius,Gold,24,1.35f*unit);
                        Trace(preview.CueAfter,Mint,1.25f);
                        Trace(preview.ObjectAfter,Gold,1.55f);
                    }
                }
                var back=cue-direction*(ballRadius+scale*(.035f+.001f*cuePower));
                DrawCue(dl,back,direction,scale*(float)Math.Cos(lift),remote?.Cue??(bot is not null?CueStyle.Azure:settings.Cue));
            }
            foreach(var b in DisplayedPoolBalls)
                { 
                    if(!b.Pocketed) { pocketFade[b.Id]=1; DrawBall(dl,Screen(b.Position),ballRadius,b); }
                    else if(pocketFade[b.Id]>0)
                    {
                        pocketFade[b.Id]=Math.Max(0,pocketFade[b.Id]-io.DeltaTime*5);
                        if(pocketFade[b.Id]>.04f) DrawBall(dl,Screen(b.Position),ballRadius*pocketFade[b.Id],b);
                    }
                }
            if((placing||EditingLayout) && hover && !game.Active)
                dl.AddCircle(io.MousePos,ballRadius,Gold,24,1.5f*unit);
            if(!PoolReplaying) DrawWinnerBanner(dl,origin,far,unit);
            dl.PopClipRect();

            if(wide) DrawMatchSidebars(layoutStart,avail.X,left,right,size.Y,unit);
            else DrawCompactMatchPanels(unit);
            if(PoolReplaying){ DrawPoolReplayControls(); return; }
            if(onlineMode&&frame is {Session.CanChangeSeats:true} doublesFrame)
                DrawDoublesSeatControls(doublesFrame);
            if(onlineMode&&online.Seat==-1)
                DrawWatcherActions();
            else
            {
            var readyFrame=onlineMode?frame:null;
            var session=readyFrame?.Session;
            bool canReady=online.Connected&&online.Seat>=0&&session is not null&&readyFrame?.Tournament!=true&&
                (readyFrame?.State.Phase==EightBallPhase.Finished||readyFrame?.Aborted==true);
            bool isReady=session?.ReadySeats.Contains(online.Seat)==true;
            ImGui.BeginDisabled(onlineMode && !(canReady || session is null&&MyTurn&&(frame?.State.Phase==EightBallPhase.Finished||frame?.Aborted==true)));
            if(ImGui.Button(readyFrame?.Tournament==true?"Tournament rack":session is not null?(isReady?"Cancel ready":"Ready for rematch"):"Rack"))
            {
                if(canReady && session is not null) online.Send(new(isReady?"unready-rack":"ready-rack",session.Rack));
                else if(onlineMode) Send("rack"); else if(matchMode) {CancelComputerTurn();match.Rack();localStarted=false;} else { practice.Rack(); ClearPracticeShot(); practiceStatistics=new(); }
                ResetAim();
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled(game.Active||ComputerTurn);
            ImGui.BeginDisabled(!CanPlace);
            if(ImGui.Button(placing?"Cancel placement":"Place cue")) placing=!placing;
            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.SetNextItemWidth(93*unit);
            ImGui.SliderFloat("Power",ref power,1,100,"%.0f%%");
            ImGui.SameLine();
            DrawEnglish(unit);
            ImGui.SameLine();
            ImGui.BeginDisabled(!ready);
            DrawFineAim(unit);
            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.SetNextItemWidth(83*unit);
            ImGui.SliderFloat("Lift",ref elevation,0,60,"%.0f deg");
            if(ImGui.IsItemHovered()) ImGui.SetTooltip("Cue elevation. Combine with side English for a curved shot on the cloth.");
            ImGui.SameLine();
            ImGui.BeginDisabled(placing||game.Cue.Pocketed||!ShootReady);
            if(ImGui.Button("Shoot"))
            {
                var offset=new V(spinX,spinY).ClampSpin();
                var speed=ShotSpeed;
                int? ball=NeedsCall?(OnEight?8:callBall):null;
                int? pocket=NeedsCall?callPocket:null;
                bool accepted=onlineMode?Send("shoot",angle,speed,offset.X,offset.Y,false,ball,pocket,push,Elevation):
                    matchMode?match.Shoot(angle,speed,offset,false,ball,pocket,push,Elevation):ShootPractice(speed,offset);
                if(accepted)
                {
                    locked=false;
                    if(onlineMode) waitingForShot=true; else ResetShot();
                }
            }
            ImGui.EndDisabled();
            ImGui.EndDisabled();
            if(IsMatch && !game.Active && (onlineMode?MyTurn:!ComputerTurn))
            {
                if(RulesState.PushDecision)
                {
                    if(RulesState.MissedCallChoice)ImGui.TextUnformatted("Missed call · Choose who plays next");
                    if(ImGui.Button("Take shot")) { if(onlineMode) Send("take-push"); else match.DecidePush(false); }
                    ImGui.SameLine();
                    if(ImGui.Button("Pass back")) { if(onlineMode) Send("return-push"); else match.DecidePush(true); }
                }
                else if(RulesState.PushAvailable)
                {
                    ImGui.SameLine();
                    ImGui.Checkbox("Push out",ref push);
                }
                if(NeedsCall && CanShoot) DrawCall(unit);
            }
            if(ready && onlineMode && !waitingForShot && Environment.TickCount64>=nextAim)
            {
                nextAim=Environment.TickCount64+125;
                Send("aim",Math.IEEERemainder(angle,2*Math.PI),ShotSpeed,lift:Elevation);
            }
            }
            DrawTray(unit);
            if(onlineMode)
            {
                ImGui.TextDisabled(OnlineStatus());

            }
            else if(matchMode) ImGui.TextDisabled(MatchStatus());
            else ImGui.TextDisabled(EditingLayout?"Editing layout  /  Finish layout to resume play":game.Active?"Shot in motion":game.TimedOut?"Shot stopped at the simulation time limit":
                placing?"Click the cloth to place the cue ball":game.Cue.Pocketed?"Scratch  /  Place cue to continue":
                "Mouse aim  /  Click to lock  /  Fine Aim to trim");
        }
        finally
        {
            ImGui.End();
            try { DrawCollections(unit,view); DrawTournaments(unit,view); } finally { ImGui.PopStyleColor(8); }
        }
    }

    private void PollLobby()
    {
        if(ending is {IsCompleted:true} closed)
        {
            ending=null;
            var target=endTarget; endTarget=null;
            try
            {
                closed.GetAwaiter().GetResult();
                if(target is not null) seats.Forget(target.Url,target.Table);
                if(target is not null) watchTickets.RemoveAll(t=>SameRelay(t.Url,target.Url)&&t.Table==target.Table);
                if(target?.Table==room && target.Url==url)
                {
                    online.Dispose(); pendingSeatCheck=null; room=token=""; showConnect=true;
                    RefreshLobby();
                }
                endNotice="Table ended and removed from the lobby.";
            }
            catch(Exception e) { endNotice=e.Message; }
        }
        if(refreshing is {IsCompleted:true} updated)
        {
            refreshing=null;
            try { listings=updated.GetAwaiter().GetResult(); lobbyAvailable=true; lobbyStatus=""; }
            catch(Exception e) { lobbyAvailable=false; lobbyStatus=e.Message; }
        }
        if(joining is {IsCompleted:true} entered)
        {
            joining=null;
            try
            {
                var ticket=entered.GetAwaiter().GetResult();
                if(!onlineMode) return;
                var ticketSeat=new SavedSeat(pendingUrl,ticket.Code,ticket.Token,ticket.Seat,ticket.Owner);
                seats.Remember(ticketSeat);
                ConnectSeat(ticketSeat,false);

                showConnect=false; lobbyStatus="";
            }
            catch(Exception e) { lobbyStatus=e.Message; }
        }
    }

    private void DrawEndTable()
    {
        if(showEnd) { ImGui.OpenPopup("End online table?"); showEnd=false; }
        if(ImGui.BeginPopup("End online table?"))
        {
            ImGui.TextUnformatted("End this online table for everyone? The current rack will be discarded.");
            if(ImGui.Button("End Table") && endTarget is { } target && ending is null)
            {
                ending=lobby.End(target);
                endNotice="Ending table...";
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if(ImGui.Button("Cancel")) { endTarget=null; ImGui.CloseCurrentPopup(); }
            ImGui.EndPopup();
        }
        if(endNotice.Length>0)
        {
            ImGui.TextUnformatted(endNotice);
            ImGui.SameLine();
            if(ImGui.SmallButton("Dismiss##end")) endNotice="";
        }
    }

    private void ConnectSeat(SavedSeat handle,bool resume)
    {
        arcade=false;
        bool sameTicket=SameRelay(handle.Url,url)&&handle.Table==room&&handle.Token==token;
        var previous=resume&&sameTicket?online.Frame:null;
        url=handle.Url; room=handle.Table; token=handle.Token;
        reconnectAttempts=0;nextReconnect=0;
        seats.Remember(handle);
        pendingSeatCheck=handle;
        lastObservedSeat=-2;
        ResetAim(); shownSeq=-1; shownShooter=-1;
        string name=string.IsNullOrWhiteSpace(guestName)?characterLabel():guestName;
        boardMode=pokerMode=bowlingMode=dartsMode=false; dartSeenThrow=-1; CancelDartGesture();
        online.Connect(url,room,token,resume,name,previous);
        showConnect=false;
        lobbyStatus="";
    }

    private bool Send(string kind,double angle=0,double speed=0,double x=0,double y=0,bool call=false,int? ball=null,int? pocket=null,bool pushOut=false,double lift=0)
        => MyTurn && frame is { } f && online.Send(new(kind,f.Seq,angle,speed,x,y,call,ball,pocket,pushOut,lift,settings.Cue));
    private static string SeatName(TableFrame f,int seat,bool showAway=false)
        => f.Guests?.FirstOrDefault(g=>g.Seat==seat) is { } guest
            ?guest.Name+(showAway&&!guest.Connected?" (away)":""):f.Guests is null?$"Player {seat+1}":"Open seat";

    private void DrawSession(TableFrame f)
    {
        if(f.Session is { } session)
        {
            string round=f.Darts is null?"Rack":"Leg";
            ImGui.TextUnformatted(f.Options.PartyPool?$"{f.Options.GameLabel}  ·  Rack {session.Rack}":f.Options.WinnerStays?$"{round} {session.Rack}  ·  Winner stays":
                $"{round} {session.Rack}  ·  Session {session.HomeWins}–{session.AwayWins}");
            if(f.Options.WinnerStays)
            {
                ImGui.SameLine();
                DrawStandings(session);
            }
            if(!f.Tournament&&(f.Aborted||f.State.Phase==EightBallPhase.Finished))
            {
                ImGui.SameLine();
                ImGui.TextUnformatted($"Ready {session.ReadySeats.Length}/{f.Options.SeatsRequired}");
                if(f.Options.Doubles||f.Options.PartyPool)
                {
                    var ready = new List<string>();
                    var waiting = new List<string>();
                    for (int seat = 0; seat < f.Options.SeatsRequired; seat++)
                    {
                        string name = SeatName(f, seat, showAway: true);
                        if (f.Guests is not null && !f.Guests.Any(guest => guest.Seat == seat))
                            name = $"Open seat {seat + 1}";
                        (session.ReadySeats.Contains(seat) ? ready : waiting).Add(name);
                    }
                    ImGui.TextWrapped($"Ready: {(ready.Count == 0 ? "Nobody yet" : string.Join(" · ", ready))}");
                    if (waiting.Count > 0)
                        ImGui.TextWrapped($"Waiting: {string.Join(" · ", waiting)}");
                }
            }
        }
        if(f.Options.PartyPool){DrawPoolStandings(f);return;}
        ImGui.TextWrapped(f.Options.Doubles
            ?$"Team 1  {SeatName(f,0,true)} + {SeatName(f,2,true)}   vs   Team 2  {SeatName(f,1,true)} + {SeatName(f,3,true)}"
            :$"{SeatName(f,0,true)}   vs   {SeatName(f,1,true)}");
        if(f.Options.Doubles && online.Seat>=0 && f.Session is { NextSeats.Length:2 } rotation &&
            f.State.Phase!=EightBallPhase.Finished&&!f.Aborted)
        {
            int team=online.Seat%2, shooter=ShooterSeat(f);
            int next=rotation.NextSeats[team];
            if(!f.Moving && shooter%2==team) next^=2;
            ImGui.TextWrapped($"Shooting now  ·  {SeatName(f,shooter)}   /   Next for your team  ·  {SeatName(f,next)}");
        }
    }

    private string OnlineStatus()
    {
        if(!online.Connected || frame is not { } f) return online.ConnectionStatus;
        var prefix=(online.Seat>=0?$"Playing as {SeatName(f,online.Seat)}":online.ConnectionStatus)+"  /  ";
        if(f.Aborted) return prefix+"Match stopped";
        if(f.State.Winner is int winner) return prefix+(f.Options.Doubles?$"Team {winner+1} wins":$"{SeatName(f,winner)} wins");
        if(f.Session?.WaitingForPlayers==true) return prefix+"Waiting for seats";
        var turn=SeatName(f,ShooterSeat(f));
        var status=f.Moving?" shooting":f.State.PushDecision?" / Take shot or pass back":
            f.NeedsPlacement?(f.State.Phase==EightBallPhase.Break?" / Place behind the head string":$" / Ball in hand ({FeedText.FoulLabel(f.Foul??Foul.None)})"):
            f.State.Phase==EightBallPhase.Break?" / Break":f.Options.PartyPool?" / To shoot":f.Options.RotationPool?
                $" / Fouls P1 {f.State.FoulsZero}, P2 {f.State.FoulsOne}":$" / {f.State.Group}";
        return prefix+turn+status;
    }

    private string MatchStatus()
    {
        var s=match.State;
        if(match.Aborted) return "Match stopped  /  Rack to restart";
        if(s.Winner is int winner) return $"{LocalPlayer(winner)} won  /  Rack for a new match";
        if(game.Active) return $"{LocalPlayer(s.Shooter)}  /  Shot in motion";
        if(ComputerTurn) return computerAim is null?$"{LocalPlayer(s.Shooter)} is thinking…":$"{LocalPlayer(s.Shooter)} is aiming…";
        var player=$"{LocalPlayer(s.Shooter)}  /  {(s.Phase==EightBallPhase.Break?"Break":Options.Game==GameKind.EightBall?s.Group.ToString():Options.GameLabel)}";
        if(match.NeedsPlacement) return $"{player}  /  {(s.Phase==EightBallPhase.Break?"Place behind the head string":$"Ball in hand ({FeedText.FoulLabel(match.LastRuling?.Foul??Foul.None)})")}";
        return $"{player}  /  {(s.PushDecision?"Take the shot or pass it back":"Click to lock; Fine Aim to trim")}";
    }

    private void ResetAim() { locked=placing=waitingForShot=false; angle=0; ResetShot(); }
    private void ResetShot() { power=60; spinX=spinY=elevation=0; preview=null; layoutChange++; callBall=callPocket=-1; push=false; }
    private void DrawSettings(float unit)
    {
        if(UtilityButton("Settings",110,unit))
        {
            relayDraft=settings.CustomRelay??"";relayError="";
            ImGui.OpenPopup("Poolshark settings");
        }
        if(!ImGui.BeginPopup("Poolshark settings")) return;
        using var readable=fonts.Readable?.Push();
        DisplayHeading("SETTINGS");
        AccentText("POOL PRACTICE");
        ImGui.BeginDisabled(IsMatch || practice.Tick>0 || practice.Active);
        var mode=settings.PracticeAimGuide??(settings.PracticeGuides?GuideMode.Full:GuideMode.Off);
        if(PickGuide("Practice shot guides",ref mode))
        { settings.PracticeAimGuide=mode; settings.PracticeGuides=mode==GuideMode.Full; preview=null; saveSettings(); }
        ImGui.EndDisabled();
        ImGui.Separator();
        DrawSoundSettings();
        ImGui.Separator();
        if(ImGui.CollapsingHeader("Darts sensitivity"))DrawDartTuningSettings(unit);
        if(ImGui.CollapsingHeader("Relay connection"))
            if(DrawRelaySettingsFields(unit))ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private static (uint Top,uint Bottom,uint Rail,uint Cushion,uint Nose) Palette(TableStyle style) => style switch
    {
        TableStyle.TournamentBlue=>(0xffac7338u,0xff775126u,0xff302b27u,0xff956635u,0xffb37b4du),
        TableStyle.Walnut=>(0xff536d34u,0xff324920u,0xff3a4e70u,0xff41663du,0xff648f54u),
        TableStyle.ArtDeco=>(0xff63732cu,0xff404f18u,0xff333325u,0xff446732u,0xff60844fu),
        TableStyle.Heritage=>(0xff416f42u,0xff2c472bu,0xff303e62u,0xff426940u,0xff66884fu),
        TableStyle.Carbon=>(0xff77644eu,0xff4d3c32u,0xff322b29u,0xff695545u,0xff8d7862u),
        _=>(0xff7b7c08u,0xff464703u,0xff302317u,0xff616207u,0xff989922u)
    };
    private static void PickOptions(ref MatchOptions options,bool tournament=false)
    {
        float unit=ImGui.GetFontSize()/16;
        bool wide=ImGui.GetContentRegionAvail().X>=440*unit;
        ImGui.SetNextItemWidth(174*unit);
        if(ImGui.BeginCombo("Game",options.GameLabel))
        {
            foreach(var choice in Enum.GetValues<GameKind>())
            {
                var next=options with { Game=choice,Skill=Skill.Slop };
                if(next.PartyPool&&tournament)continue;
                if(next.PartyPool)next=next with {Doubles=false,WinnerStays=false,PoolPlayers=Math.Clamp(next.PoolPlayers,2,8)};
                if(ImGui.Selectable(next.GameLabel,choice==options.Game))options=next;
            }
            ImGui.EndCombo();
        }
        if(options.Game==GameKind.EightBall)
        {
            if(wide)ImGui.SameLine();
            ImGui.SetNextItemWidth(160*unit);
            if(ImGui.BeginCombo("Skill",options.SkillLabel))
            {
                foreach(var choice in Enum.GetValues<Skill>())
                {
                    var next=options with { Skill=choice };
                    if(ImGui.Selectable(next.SkillLabel,choice==options.Skill)) options=next;
                }
                ImGui.EndCombo();
            }
        }
        if(options.Game==GameKind.LastCueStanding)
        {
            if(wide)ImGui.SameLine();
            int players=options.SeatsRequired;
            ImGui.SetNextItemWidth(128*unit);
            if(ImGui.SliderInt("Players",ref players,2,8))options=options with {PoolPlayers=Math.Clamp(players,2,8)};
            ImGui.TextWrapped("Three lives each. One shot per turn. Miss costs 1, scratch costs 2.");
        }
        if(options.Game==GameKind.Cutthroat)ImGui.TextWrapped("3 players · Keep your group on the table. Sink the other two.");
        if(options.Game==GameKind.TenBall)ImGui.TextWrapped("Hit the lowest ball first. Call the ball and pocket. Sink the 10 last.");
        DrawRuleSwitches(ref options);
        options=PickConditions(options);
    }

    private static string StyleName<T>(T item) where T:struct,Enum
        => System.Text.RegularExpressions.Regex.Replace(item.ToString(),"(?<=[a-z])(?=[A-Z])"," ");

    private static void DrawRuleSwitches(ref MatchOptions options)
    {
        var mode=options.EffectiveGuide;
        if(PickGuide("Shot guides",ref mode)) options=options.WithGuide(mode);
        var timed=options.ShotClockSeconds>0;
        if(ImGui.Checkbox("60-second shot clock",ref timed)) options=options with { ShotClockSeconds=timed?60:0 };
    }
    private static bool PickGuide(string label,ref GuideMode mode)
    {
        ImGui.SetNextItemWidth(130);
        if(!ImGui.BeginCombo(label,mode.ToString())) return false;
        bool changed=false;
        foreach(var choice in new[]{GuideMode.Full,GuideMode.Limited,GuideMode.Off})
            if(ImGui.Selectable(choice.ToString(),mode==choice)) { mode=choice; changed=true; }
        ImGui.EndCombo();
        return changed;
    }

    private void DrawFineAim(float unit)
    {
        if(ImGui.Button("Fine Aim"))
        {
            locked=true; fineOrigin=angle; fineDegrees=0; ImGui.OpenPopup("Fine aim adjustment");
        }
        if(!ImGui.BeginPopup("Fine aim adjustment")) return;
        ImGui.TextUnformatted("Drag to rotate the locked shot.");
        ImGui.SetNextItemWidth(215*unit);
        bool changed=ImGui.DragFloat("##aimdegrees",ref fineDegrees,.025f,-180,180,"%+.3f deg",ImGuiSliderFlags.NoInput);
        if(ImGui.Button("- 0.025")) {fineDegrees-=.025f;changed=true;}
        ImGui.SameLine();
        if(ImGui.Button("+ 0.025")) {fineDegrees+=.025f;changed=true;}
        ImGui.SameLine();
        if(ImGui.Button("Done")) ImGui.CloseCurrentPopup();
        if(changed) { locked=true; angle=Math.IEEERemainder(fineOrigin+fineDegrees*Math.PI/180,2*Math.PI); }
        ImGui.EndPopup();
    }
    private void DrawCall(float unit)
    {
        ImGui.SetNextItemWidth(125*unit);
        if(OnEight) ImGui.TextUnformatted("Call the 8");
        else if(ImGui.BeginCombo("Ball",callBall<0?"Choose ball":callBall.ToString()))
        {
            foreach(var b in game.Balls.OrderBy(b=>b.Id))
                if(!b.Pocketed&&b.Id!=0&&(Options.Game==GameKind.TenBall
                    ? b.Id!=10||!game.Balls.Any(other=>other.Id is >0 and <10&&!other.Pocketed)
                    : b.Id!=8&&(RulesState.Group==BallGroup.Open||EightBall.GroupOf(b.Id)==RulesState.Group)))
                    if(ImGui.Selectable(b.Id.ToString(),callBall==b.Id)) callBall=b.Id;
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(135*unit);
        if(ImGui.BeginCombo("Pocket",callPocket<0?"Choose pocket":PocketNames[callPocket]))
        {
            for(int i=0;i<PocketNames.Length;i++)
                if(ImGui.Selectable(PocketNames[i],callPocket==i)) callPocket=i;
            ImGui.EndCombo();
        }
    }

    private void DrawEnglish(float unit)
    {
        if(ImGui.Button("English")) ImGui.OpenPopup("English picker");
        if(ImGui.IsItemHovered()) ImGui.SetTooltip($"Side {spinX:+0.00;-0.00;0.00}  /  Height {spinY:+0.00;-0.00;0.00}");
        if(!ImGui.BeginPopup("English picker")) return;
        ImGui.TextUnformatted("Cue tip placement");
        var at=ImGui.GetCursorScreenPos();
        float r=91*unit;
        var center=at+new Vector2(r+3*unit);
        ImGui.InvisibleButton("##tip",new Vector2(2*r+6*unit));
        if(ImGui.IsItemActive() && ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            var d=(ImGui.GetIO().MousePos-center)/(r*.79f);
            if(d.LengthSquared()>1) d=Vector2.Normalize(d);
            spinX=d.X*.45f; spinY=-d.Y*.45f;
        }
        var dl=ImGui.GetWindowDrawList();
        dl.AddCircleFilled(center,r,0xff91a299,64);
        for(int i=0;i<11;i++)
        {
            float f=i/11f; uint b=(uint)(155+74*f),g=(uint)(180+60*f),red=(uint)(173+72*f);
            dl.AddCircleFilled(center-new Vector2(r*.21f,r*.26f)*f,r*(.98f-.83f*f),
                0xff000000|(b<<16)|(g<<8)|red,56);
        }
        dl.AddCircle(center,r*.79f,0x80747c62,56,1.2f);
        dl.AddLine(center-new Vector2(0,r*.79f),center+new Vector2(0,r*.79f),0x60536352);
        dl.AddLine(center-new Vector2(r*.79f,0),center+new Vector2(r*.79f,0),0x60536352);
        var tip=center+new Vector2(spinX,-spinY)*(r*.79f/.45f);
        dl.AddCircleFilled(tip,6*unit,0xff334a99,20);
        dl.AddCircle(tip,7*unit,0xffe3f2fc,20);
        if(ImGui.SmallButton("Center")) spinX=spinY=0;
        ImGui.SameLine();
        if(ImGui.SmallButton("Done")) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void DrawTray(float unit)
    {
        ImGui.TextDisabled("BALL RETURN  /  First sunk to last");
        ImGui.SameLine(); DrawPoolStatistics();
        ImGui.SameLine(); DrawPoolReplayButton();
        var at=ImGui.GetCursorScreenPos();
        float height=31*unit;
        var end=at+new Vector2(Math.Min(ImGui.GetContentRegionAvail().X,600*unit),height);
        var dl=ImGui.GetWindowDrawList();
        dl.AddRectFilled(at,end,0xff161918,6*unit);
        dl.AddRect(at,end,0xff555951,6*unit);
        var history=game.Sunk;
        for(int i=0;i<history.Count;i++)
        {
            int id=history[i];
            if(id is <1 or >15) continue;
            var center=at+new Vector2((16+28*i)*unit,height/2);
            if(center.X+12*unit>end.X) break;
            DrawBall(dl,center,11*unit,new Ball(id,default));
        }
        ImGui.Dummy(new Vector2(end.X-at.X,height));
    }

    private static void DrawCabinet(ImDrawListPtr dl,Vector2 a,Vector2 b,Vector2 cloth,Vector2 far,float unit,TableStyle style)
    {
        void Border(float inset,float rounding,uint color,float thickness=1)
            => dl.AddRect(a+new Vector2(unit*inset),b-new Vector2(unit*inset),color,unit*rounding,unit*thickness);
        Border(5,8,0xff616b64);
        var gap=Vector2.Min(cloth-a,b-far);
        var width=Math.Min(gap.X,gap.Y);
        var center=(a+b)/2;
        if(style==TableStyle.Walnut || style==TableStyle.Heritage)
        {
            Border(8,9,0xff263345,2);
            Border(11,10,0xff806e55,1.4f);
            Border(14,10,0xff314352,2.3f);
            for(int i=0;i<7;i++)
            {
                var y=width*(.18f+.044f*i);
                dl.AddLine(new(a.X+width*.8f,a.Y+y),new(b.X-width*.8f,a.Y+y),0x60486c89,.7f*unit);
                dl.AddLine(new(a.X+width*.8f,b.Y-y),new(b.X-width*.8f,b.Y-y),0x60486c89,.7f*unit);
            }
        }
        if(style==TableStyle.TournamentBlue || style==TableStyle.Carbon)
        {
            Border(7,7,0xff878880,1.6f);
            Border(10,7,0xff151914,1.1f);
            if(style==TableStyle.Carbon)
                for(int i=1;i<=22;i++)
                {
                    float x=a.X+(b.X-a.X)*i/23;
                    foreach(float y in new[]{a.Y+width*.27f,b.Y-width*.27f})
                        dl.AddLine(new(x-unit*7,y+unit*3),new(x+unit*7,y-unit*3),0x504e5754,1.5f*unit);
                }
        }
        if(style==TableStyle.ArtDeco || style==TableStyle.Heritage)
        {
            uint metal=style==TableStyle.ArtDeco?0xff74b9e2u:0xff78a8b9u;
            Border(8,9,metal,1.4f);
            Border(12,8,0xff272323,1.2f);
            foreach(float y in new[]{a.Y+width*.43f,b.Y-width*.43f})
                foreach(float x in new[]{(a.X+center.X)/2,(center.X+b.X)/2})
                {
                    Diamond(dl,new(x,y),4.7f*unit);
                    dl.AddLine(new(x-18*unit,y),new(x-7*unit,y),metal,1.4f*unit);
                    dl.AddLine(new(x+7*unit,y),new(x+18*unit,y),metal,1.4f*unit);
                }
        }
        if(style!=TableStyle.Graphite)
        {
            uint cap=style==TableStyle.TournamentBlue||style==TableStyle.Carbon?0xff686d67u:0xff74614cu;
            float d=width*.41f;
            dl.AddTriangleFilled(a+new Vector2(3*unit),a+new Vector2(d,3*unit),a+new Vector2(3*unit,d),cap);
            dl.AddTriangleFilled(new(b.X-3*unit,a.Y+3*unit),new(b.X-d,a.Y+3*unit),new(b.X-3*unit,a.Y+d),cap);
            dl.AddTriangleFilled(new(a.X+3*unit,b.Y-3*unit),new(a.X+d,b.Y-3*unit),new(a.X+3*unit,b.Y-d),cap);
            dl.AddTriangleFilled(b-new Vector2(3*unit),new(b.X-d,b.Y-3*unit),new(b.X-3*unit,b.Y-d),cap);
        }
    }
    private static void DrawCushions(ImDrawListPtr dl,Vector2 origin,float scale,uint cushion,uint nose,Practice? table=null)
    {
        float w=(float)Practice.Width,h=(float)Practice.Height, mid=w/2;
        float corner=(float)((table?.CornerOpening??Practice.CornerMouth)/Math.Sqrt(2)), side=(float)((table?.SideOpening??Practice.SideMouth)/2);
        Vector2 P(float x,float y)=>origin+new Vector2(x,y)*scale;
        void Long(float a,float b,float aa,float bb,float y,float flip)
        {
            dl.AddQuadFilled(P(a,y),P(b,y),P(bb,y+flip*.051f),P(aa,y+flip*.051f),cushion);
            dl.AddLine(P(a,y),P(b,y),nose,Math.Max(1,scale*.0025f));
        }
        foreach(float f in new[]{-1f,1f})
        {
            float y=f<0?0:h,x=f<0?0:w;
            Long(corner,mid-side,corner-.021f,mid-side+.012f,y,f);
            Long(mid+side,w-corner,mid+side-.012f,w-corner+.021f,y,f);
            dl.AddQuadFilled(P(x,corner),P(x,h-corner),P(x+f*.051f,h-corner+.021f),P(x+f*.051f,corner-.021f),cushion);
            dl.AddLine(P(x,corner),P(x,h-corner),nose,Math.Max(1,scale*.0025f));
        }
    }
    private static void Diamond(ImDrawListPtr dl,Vector2 c,float r)
        => dl.AddQuadFilled(c-new Vector2(0,r),c+new Vector2(r,0),c+new Vector2(0,r),c-new Vector2(r,0),Gold);
    private static void DrawBall(ImDrawListPtr dl,Vector2 p,float r,Ball ball)
    {
        int id=ball.Id;
        var shadow=p+new Vector2(r*.14f,r*.24f);
        dl.AddCircleFilled(shadow,r*1.17f,0x290e0b05,28);
        dl.AddCircleFilled(shadow,r*1.05f,0x520e0b05,28);
        dl.AddCircleFilled(shadow,r*.91f,0x640e0b05,28);
        var color=Colors[id>8?id-8:id];
        dl.AddCircleFilled(p,r,id>8?Ivory:color,24);
        if(id>8 && r>=3)
        {
            // Sample the visible sphere. The band is fixed to the ball's
            // local equator, so it turns under draw, follow and side spin.
            var pole=Vector3.Transform(Vector3.UnitY,ball.Orientation);
            int rows=Math.Clamp((int)(r*2),10,32);
            for(int j=0;j<rows;j++)
            {
                float y=(j+.5f)*2/rows-1;
                float edge=MathF.Sqrt(1-y*y)*.985f;
                int start=-1;
                for(int i=0;i<=rows;i++)
                {
                    float x=edge*((i+.5f)*2/rows-1);
                    float z=MathF.Sqrt(MathF.Max(0,1-y*y-x*x));
                    bool band=i<rows && MathF.Abs(x*pole.X+y*pole.Y+z*pole.Z)<.47f;
                    if(band && start<0) start=i;
                    if(!band && start>=0)
                    {
                        var a=p+new Vector2(edge*(2f*start/rows-1)*r,(y-1f/rows)*r);
                        var b=p+new Vector2(edge*(2f*i/rows-1)*r,(y+1f/rows)*r);
                        dl.AddRectFilled(a,b,color);
                        start=-1;
                    }
                }
            }
        }
        // A broad stationary rim shadow gives the spinning stripe the same curvature as the solid balls.
        if(r>=4)
        {
            for(int band=0;band<6;band++)
            {
                float t=band/6f;
                dl.AddCircle(p+new Vector2(.035f,.065f)*r*(1-t),r*(.89f-.32f*t),
                    (uint)(36-5*band)<<24|0x0020180c,32,r*.093f);
            }
            dl.AddCircleFilled(p-new Vector2(.22f,.26f)*r,r*.45f,0x14ffffff,24);
        }
        var mark=Vector3.Transform(Vector3.UnitZ,ball.Orientation);
        if(mark.Z<0) mark=-mark;
        if(id==0)
        {
            DrawCueDot(dl,p,r,mark);
            var other=Vector3.Transform(Vector3.UnitX,ball.Orientation);
            DrawCueDot(dl,p,r,other.Z>0?other:-other);
        }
        else if(r>=5 && mark.Z>.36f)
        {
            float patch=r*.48f*MathF.Sqrt(mark.Z);
            var point=p+new Vector2(mark.X,mark.Y)*(r*.77f);
            dl.AddCircleFilled(point,patch,Ivory,16);
            if(patch>=3.8f && mark.Z>.55f)
            {
                float font=patch*1.62f;
                var number=id.ToString();
                dl.AddText(ImGui.GetFont(),font,point-new Vector2(font*(id>9?.55f:.28f),font*.53f),0xff26302c,number);
            }
        }
        // Lighting is stationary while the surface markings rotate.
        dl.AddCircle(p,r,0x90401f17,24,1);
        dl.AddCircleFilled(p-new Vector2(r*.38f,r*.43f),r*.17f,0x94ffffff,16);
        dl.AddCircleFilled(p-new Vector2(r*.16f,r*.52f),r*.067f,0xb0ffffff,12);
    }

    private static void DrawCueDot(ImDrawListPtr dl,Vector2 p,float r,Vector3 surface)
    {
        if(surface.Z>.30f && r>=4)
            dl.AddCircleFilled(p+new Vector2(surface.X,surface.Y)*(r*.87f),r*.11f*MathF.Sqrt(surface.Z),0xff535ea7,12);
    }
}

internal static class SpinLimit
{
    public static V ClampSpin(this V v) => v.Length>.45?v.Unit*.45:v;
}





















