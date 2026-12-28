using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private bool dartsMode, darts501, dartHeld, dartNewVisit;
    private int dartOpponent;
    private long dartCpuDue;
    private readonly DartLeg dartLeg=new();
    private DartDistance dartDistance=DartDistance.Regulation;
    private float dartSensitivity=1;
    private bool dartTuningLoaded;
    private readonly List<DartSample> dartSamples=[];
    private readonly List<DartThrow> dartMarks=[];
    private DartThrow? dartLast;
    private ScoredDart? dartLastScore;
    private V dartAim;
    private Vector2 dartPress;
    private float dartPressRadius;
    private long dartFlightStart;
    private int dartStarter, practiceTotal, practiceThrows;
    private string dartNotice="";
    private readonly System.Diagnostics.Stopwatch dartClock=System.Diagnostics.Stopwatch.StartNew();
    private string dartOnlineRoom="";
    private long dartSeenThrow=-1,dartOnlineFlight,dartPendingSeq=-1,dartSendTime;
    private int dartSeenReject;

    private static void PickCompetitionGame(ref MatchOptions options,bool tournament=false)
    {
        bool useDarts=options.Darts is not null;
        ImGui.SetNextItemWidth(136);
        if(ImGui.BeginCombo("Discipline",options.Poker is not null?"Poker":options.Bowling is not null?"Bowling":useDarts?"Darts 501":"Pool"))
        {
            if(ImGui.Selectable("Pool",!useDarts&&options.Bowling is null&&options.Poker is null)) options=options with {Darts=null,Bowling=null,Poker=null,PokerBots=0};
            if(ImGui.Selectable("Poker",options.Poker is not null)) options=new MatchOptions(Poker:10);
            if(ImGui.Selectable("Bowling",options.Bowling is not null)) options=new MatchOptions(Bowling:BowlingFormat.Singles2,Break:BreakChoice.Random);
            if(ImGui.Selectable("Darts 501",useDarts)) options=options with
            {Poker=null,PokerBots=0,Bowling=null,Darts=DartDistance.Regulation,Cloth=default,Pockets=default,Game=GameKind.EightBall,Skill=Skill.Slop,Doubles=false,ShotClockSeconds=0};
            ImGui.EndCombo();
        }
        if(options.Darts is DartDistance distance)
        {
            PickDartDistance(ref distance);
            options=options with {Darts=distance};
        }
        else if(options.Poker is int cap)
        {
            var variant=PickPoker(options.Variant);
            cap=tournament?variant.Limit():Math.Min(cap,variant.Limit());
            options=options with {Variant=variant,Poker=cap,PokerBots=Math.Min(options.PokerBots,cap-1)};
            if(!tournament)
            {
                if(ImGui.SliderInt("Max seats",ref cap,2,variant.Limit()))
                    options=options with {Poker=cap,PokerBots=Math.Min(options.PokerBots,cap-1)};
                int bots=options.PokerBots;
                if(ImGui.SliderInt("Online bots",ref bots,0,cap-1)) options=options with {PokerBots=bots};
            }
        }
        else if(options.Bowling is not null)
        {
            if(!tournament&&ImGui.BeginCombo("Format",options.FormatLabel))
            {
                foreach(var mode in Enum.GetValues<BowlingFormat>())
                {
                    var candidate=options with {Bowling=mode};
                    if(ImGui.Selectable(candidate.FormatLabel,mode==options.Bowling)) options=candidate;
                }
                ImGui.EndCombo();
            }
            options=LaneSetup(options);
        }
        else PickOptions(ref options,tournament);
    }
    private static void PickDartDistance(ref DartDistance selected)
    {
        ImGui.SetNextItemWidth(152);
        if(!ImGui.BeginCombo("Distance##darts",$"{selected} · {DartFlick.Metres(selected):0.00} m")) return;
        foreach(var distance in Enum.GetValues<DartDistance>())
            if(ImGui.Selectable($"{distance} · {DartFlick.Metres(distance):0.00} m",selected==distance)) selected=distance;
        ImGui.EndCombo();
    }

    private void CancelDartGesture() { dartHeld=false; dartSamples.Clear(); }
    private void ResetDarts(bool switchStarter=false)
    {
        if(switchStarter) dartStarter=1-dartStarter;
        dartLeg.Reset(dartStarter);
        dartMarks.Clear(); dartLast=null; dartLastScore=null; dartFlightStart=0;
        practiceTotal=practiceThrows=0; dartNotice=""; dartNewVisit=false;
        CancelDartGesture();
    }
    private void DrawDarts(float unit,TableFrame? live=null)
    {
        EnsureDartTuning();
        DisplayHeading(live is null?"DARTS  /  AFTER HOURS":"DARTS  /  ONLINE 501");
        if(live is not null)
        {
            ObserveOnlineDarts(live);
            if(live.Guests is not null) DrawSession(live);
            if(live.Tournament) DrawForfeit();
            if(online.Seat<0) DrawWatcherActions();
            else if(live.Darts?.Winner is not null&&live.Session is { } session&&!live.Tournament)
            {
                bool ready=session.ReadySeats.Contains(online.Seat);
                ImGui.BeginDisabled(!online.Connected);
                if(ImGui.Button(ready?"Cancel ready":"Ready for another leg"))
                    online.Send(new(ready?"unready-rack":"ready-rack",session.Rack));
                ImGui.EndDisabled();
            }
            ImGui.TextDisabled(live.Options.Darts is DartDistance distance?$"{distance} · {DartFlick.Metres(distance):0.00} m · Double out":"Double out");
        }
        else
        {
        if(NavTab("Practice##darts",!darts501,unit)&&darts501)
        { darts501=false; ResetDarts(); }
        ImGui.SameLine();
        if(NavTab("Local 501##darts",darts501,unit)&&!darts501)
        { darts501=true; ResetDarts(); }
        ImGui.SameLine();
        if(ImGui.Button(!darts501?"Clear darts":dartLeg.Winner is null?"Restart 501":"Play another leg"))
            ResetDarts(darts501&&dartLeg.Winner is not null);
        if(darts501&&PickArcadeOpponent("darts-cpu",ref dartOpponent,false,unit)) { dartStarter=0; ResetDarts(); }
        TickDartComputer();
        bool locked=darts501&&dartLast is not null&&dartLeg.Winner is null;
        ImGui.BeginDisabled(locked||dartHeld);
        PickDartDistance(ref dartDistance);
        ImGui.EndDisabled();
        }
        ImGui.SameLine();
        if(ImGui.SmallButton("Mouse tuning")) ImGui.OpenPopup("Dart mouse tuning");
        if(ImGui.BeginPopup("Dart mouse tuning"))
        {
            DrawDartTuningSettings(unit);
            ImGui.EndPopup();
        }
        ImGui.TextWrapped("Aim at the board, hold left mouse, flick upward, then release.");

        var avail=ImGui.GetContentRegionAvail();
        bool aside=avail.X>=650*unit;
        float rail=aside?205*unit:0;
        float board=Math.Max(105*unit,Math.Min(avail.X-rail-8*unit,avail.Y-(aside?12:100)*unit));
        var panel=ImGui.GetCursorScreenPos();
        if(!aside)
        {
            DrawDartCompactScores(live);
            if(live is not null)
            {
                if(ImGui.SmallButton("Spectators")) ImGui.OpenPopup("##dartsCompactViewers");
                if(ImGui.BeginPopup("##dartsCompactViewers")) { DrawSpectators(); ImGui.EndPopup(); }
                ImGui.SameLine(); DrawDartFeedButton(unit);
            }
        }
        float boardArea=ImGui.GetContentRegionAvail().X-rail;
        float inset=Math.Max(0,(boardArea-board)*.5f);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX()+inset);
        var start=ImGui.GetCursorScreenPos();
        var center=start+new Vector2(board*.5f);
        float radius=board*.341f;
        ImGui.InvisibleButton("##Dartboard",new(board),ImGuiButtonFlags.MouseButtonLeft);
        bool hovered=ImGui.IsItemHovered();
        bool canThrow=live is null?!darts501||dartLeg.Winner is null&&(dartOpponent==0||dartLeg.Shooter==0):
            online.Connected&&online.Seat>=0&&live.Darts is {Winner:null} state&&online.Seat==state.Shooter&&
            live.Session?.WaitingForPlayers!=true&&dartPendingSeq<0;
        long flight=live is null?dartFlightStart:dartOnlineFlight;
        ReadDartInput(center,radius,hovered,canThrow,live,flight);
        IReadOnlyList<DartThrow> marks=live?.Darts?.Visit??(IReadOnlyList<DartThrow>)dartMarks;
        DrawDartboard(ImGui.GetWindowDrawList(),center,radius,start,new Vector2(board),unit,hovered&&canThrow,marks,
            live is null?dartFlightStart:dartOnlineFlight,live is null&&!darts501);
        if(aside)
        {
            var next=ImGui.GetCursorScreenPos();
            ImGui.SetCursorScreenPos(panel+new Vector2(avail.X-rail,0));
            ImGui.PushStyleColor(ImGuiCol.ChildBg,CircuitPanel);
            if(ImGui.BeginChild("##DartScoreboard",new(rail-3*unit,Math.Min(board,(live is null?355:490)*unit)),true)) DrawDartScores(unit,live,marks);
            ImGui.EndChild();
            ImGui.PopStyleColor();
            ImGui.SetCursorScreenPos(next);
        }
        else if(marks.LastOrDefault() is var last&&marks.Count>0)
            ImGui.TextWrapped($"{last.Hit.Label}  ·  {last.Feedback}  ·  Pace {last.Pace:0.0} / {DartFlick.IdealPace:0.0}");
        if(dartNotice.Length>0) ImGui.TextWrapped(dartNotice);
    }
    private void SaveSensitivity() { settings.DartSensitivity=dartSensitivity; saveSettings(); }
    private void EnsureDartTuning()
    {
        if(dartTuningLoaded)return;
        dartSensitivity=float.IsFinite(settings.DartSensitivity)?Math.Clamp(settings.DartSensitivity,.5f,2):1;
        dartTuningLoaded=true;
    }
    private void DrawDartTuningSettings(float unit)
    {
        EnsureDartTuning();
        ImGui.SetNextItemWidth(200*unit);
        ImGui.SliderFloat("Flick sensitivity",ref dartSensitivity,.5f,2f,"%.2fx");
        if(ImGui.IsItemDeactivatedAfterEdit())SaveSensitivity();
        if(ImGui.Button("Reset to 1.00x")){dartSensitivity=1;SaveSensitivity();}
        ImGui.TextWrapped("Adjust this if clean flicks consistently read soft or fast.");
    }

    private void ObserveOnlineDarts(TableFrame live)
    {
        if(live.Darts is not { } d) return;
        if(dartOnlineRoom!=room||dartSeenThrow<0)
        {
            dartOnlineRoom=room; dartSeenThrow=d.ThrowNumber; dartOnlineFlight=0;
            dartPendingSeq=-1; dartSeenReject=online.Rejected; dartNotice="";
        }
        if(dartSeenThrow!=d.ThrowNumber)
        {
            dartSeenThrow=d.ThrowNumber; dartOnlineFlight=Environment.TickCount64;
            dartPendingSeq=-1; dartNotice="";
        }
        if(dartSeenReject!=online.Rejected)
        {
            dartSeenReject=online.Rejected; dartPendingSeq=-1;
            dartNotice=online.ConnectionStatus;
        }
        if(dartPendingSeq>=0&&Environment.TickCount64-dartSendTime>2500)
        { dartPendingSeq=-1; dartNotice="No throw confirmation. Check your connection."; }
    }
    private void ReadDartInput(Vector2 center,float radius,bool hovered,bool canThrow,TableFrame? live,long flight)
    {
        var mouse=ImGui.GetIO().MousePos;
        long stamp=Environment.TickCount64;
        bool flying=flight!=0&&stamp-flight<255;
        bool valid=float.IsFinite(mouse.X)&&float.IsFinite(mouse.Y)&&Math.Abs(mouse.X)<1_000_000&&Math.Abs(mouse.Y)<1_000_000;
        if(!canThrow) { if(dartHeld) CancelDartGesture(); return; }
        if(dartHeld&&(!valid||!ImGui.IsWindowFocused()||Math.Abs(dartPressRadius-radius)>2))
        { CancelDartGesture(); dartNotice="Throw cancelled."; return; }
        if(!dartHeld)
        {
            if(!valid||!hovered||flying||!ImGui.IsItemClicked(ImGuiMouseButton.Left)) return;
            dartHeld=true; dartPress=mouse; dartPressRadius=radius; dartNotice="";
            dartAim=new((mouse.X-center.X)/radius,(mouse.Y-center.Y)/radius);
            dartSamples.Clear();
        }
        if(ImGui.IsMouseClicked(ImGuiMouseButton.Right)) { CancelDartGesture(); dartNotice="Throw cancelled."; return; }
        var motion=(mouse-dartPress)/dartPressRadius;
        var now=dartClock.Elapsed.TotalSeconds;
        dartSamples.Add(new(now,new(motion.X,motion.Y)));
        while(dartSamples.Count>100||dartSamples.Count>2&&dartSamples[1].Time<now-.16) dartSamples.RemoveAt(0);
        if(!ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            if(!ImGui.IsMouseDown(ImGuiMouseButton.Left)) CancelDartGesture();
            return;
        }
        bool accepted=DartFlick.TryMeasure(dartAim,dartSamples,dartSensitivity,out var input);
        CancelDartGesture();
        if(!accepted) { dartNotice="No throw. Hold, flick upward, then release."; return; }
        if(live is not null)
        {
            if(online.Send(new("dart-throw",live.Seq,Dart:input)))
            { dartPendingSeq=live.Seq; dartSendTime=stamp; }
            else dartNotice="Could not send. Try again.";
            return;
        }
        if(!DartFlick.TryThrow(input,dartDistance,(ulong)Random.Shared.NextInt64(),out var dart)) return;
        ApplyLocalDart(dart,stamp);
    }
    private string DartPlayer(int seat)=>dartOpponent==0?$"Player {seat+1}":seat==0?"You":$"CPU ({(ComputerSkill)(dartOpponent-1)})";

    private void TickDartComputer()
    {
        if(!darts501||dartOpponent==0||dartLeg.Winner is not null||dartLeg.Shooter!=1)
        { dartCpuDue=0; return; }
        long now=Environment.TickCount64;
        if(dartCpuDue==0) { dartCpuDue=now+740; return; }
        if(now<dartCpuDue) return;
        dartCpuDue=now+660;
        dartNotice="";
        ApplyLocalDart(ArcadeOpponents.Darts((ComputerSkill)(dartOpponent-1),dartLeg.Remaining(1),dartDistance,Random.Shared),now);
    }

    private void ApplyLocalDart(DartThrow dart,long stamp)
    {
        if(dartNewVisit) { dartMarks.Clear(); dartNewVisit=false; }
        dartMarks.Add(dart); dartLast=dart; dartFlightStart=stamp;
        if(darts501)
        {
            dartLastScore=dartLeg.Throw(dart.Landing);
            dartNewVisit=dartLastScore is {Result:DartVisitResult.TurnEnded or DartVisitResult.Bust};
            if(dartLastScore is {Result:DartVisitResult.Bust,Shooter:var busted})
                dartNotice=$"{DartPlayer(busted)} busted. Visit score restored.";
            if(dartLastScore is {Result:DartVisitResult.Won,Shooter:var winner})
                dartNotice=$"{DartPlayer(winner)} wins the leg.";
        }
        else
        {
            practiceThrows++; practiceTotal+=dart.Hit.Points;
            dartNewVisit=dartMarks.Count==3;
        }
    }

    private void DrawDartCompactScores(TableFrame? frame)
    {
        if(frame?.Darts is { } d) AccentText($"P1  {d.Home}    P2  {d.Away}    ·    {DartTurnLabel(frame)}");
        else if(darts501) AccentText($"{DartPlayer(0)}  {dartLeg.Remaining(0)}    {DartPlayer(1)}  {dartLeg.Remaining(1)}    ·    {DartTurnLabel()}");
        else AccentText($"Practice  ·  {practiceThrows} darts  ·  {practiceTotal} points");
    }
    private string DartTurnLabel(TableFrame? frame=null)
    {
        if(frame?.Darts is { } d)
        {
            if(d.Winner is int winner) return $"{(winner==0?d.ResultHome:d.ResultAway)??SeatName(frame,winner)} wins the leg";
            if(frame.Session?.WaitingForPlayers==true) return "Waiting for both players";
            return $"{SeatName(frame,d.Shooter)} to throw · {3-d.DartsUsed} left";
        }
        return dartLeg.Winner is int local?$"{DartPlayer(local)} wins":$"{DartPlayer(dartLeg.Shooter)}  /  {3-dartLeg.DartsUsed} darts left";
    }
    private void DrawDartScores(float unit,TableFrame? frame,IReadOnlyList<DartThrow> marks)
    {
        AccentText(frame is not null?(frame.Darts?.Winner is not null?"LEG RESULT":"ONLINE 501"):darts501?"LOCAL 501":"PRACTICE");
        ImGui.Separator();
        if(frame?.Darts is { } d)
        {
            ImGui.TextWrapped(d.ResultHome??SeatName(frame,0,true)); DisplayHeading(d.Home.ToString());
            ImGui.TextWrapped(d.ResultAway??SeatName(frame,1,true)); DisplayHeading(d.Away.ToString());
            ImGui.TextWrapped(DartTurnLabel(frame));
            if(d.Last is { Result:DartVisitResult.Bust }) ImGui.TextColored(Gold,"Bust · visit restored");
        }
        else if(darts501)
        {
            DisplayHeading($"{DartPlayer(0)}  ·  {dartLeg.Remaining(0)}");
            DisplayHeading($"{DartPlayer(1)}  ·  {dartLeg.Remaining(1)}");
            ImGui.TextWrapped(DartTurnLabel());
            ImGui.TextDisabled("Double out");
        }
        else
        {
            ImGui.TextUnformatted($"{practiceThrows} darts  ·  {practiceTotal} points");
            if(practiceThrows>0) ImGui.TextUnformatted($"{3d*practiceTotal/practiceThrows:0.0} per 3 darts");
        }
        ImGui.Dummy(new(0,5*unit));
        ImGui.Separator();
        AccentText("DARTS THIS VISIT");
        if(marks.Count==0) ImGui.TextDisabled("Waiting for a throw");
        for(int i=0;i<marks.Count;i++)
        {
            var hit=marks[i].Hit;
            ImGui.TextColored(DartInk(i),$"{i+1}.  {hit.Label}  ·  {hit.Points} pts");
        }
        if(marks.Count>0)
        {
            var last=marks[^1];
            ImGui.Separator();
            AccentText(last.Feedback);
            ImGui.TextUnformatted($"Pace  {last.Pace:0.0} / {DartFlick.IdealPace:0.0}");
        }
        if(frame is not null)
        {
            ImGui.Separator(); DrawSpectators();
            DrawDartFeedButton(unit);
        }
    }
    private void DrawDartFeedButton(float unit)
    {
        if(ImGui.SmallButton("Match feed")) ImGui.OpenPopup("##dartsFeed");
        if(!ImGui.BeginPopup("##dartsFeed")) return;
        if(ImGui.BeginChild("##dartsFeedList",new(240*unit,210*unit),true)) DrawFeed();
        ImGui.EndChild(); ImGui.EndPopup();
    }

    private void DrawDartboard(ImDrawListPtr dl,Vector2 center,float radius,Vector2 top,Vector2 size,float unit,bool hover,
        IReadOnlyList<DartThrow> marks,long flightStart,bool practice)
    {
        var edge=top+size;
        Vector2 At(double angle,double r)=>center+new Vector2((float)(Math.Sin(angle)*r*radius),-(float)(Math.Cos(angle)*r*radius));
        Vector2 Point(V p)=>center+new Vector2((float)p.X,(float)p.Y)*radius;
        dl.PushClipRect(top,edge,true);
        try
        {
            dl.AddRectFilled(top,edge,0xff141921,8*unit);
            dl.AddCircleFilled(center,(float)DartBoard.Face*radius+5*unit,0xff423124,96);
            dl.AddCircleFilled(center,(float)DartBoard.Face*radius,0xff171a1b,96);
            for(int i=0;i<20;i++)
            {
                bool dark=i%2==0;
                uint bed=dark?0xff272623:0xffd6dfeb;
                uint band=dark?0xff4448c5:0xff548137;
                double middle=i*DartBoard.Wedge;
                double a=middle-DartBoard.Wedge*.5, b=middle+DartBoard.Wedge*.5;
                Ring(a,b,DartBoard.OuterBull,DartBoard.TrebleIn,bed);
                Ring(a,b,DartBoard.TrebleIn,DartBoard.TrebleOut,band);
                Ring(a,b,DartBoard.TrebleOut,DartBoard.DoubleIn,bed);
                Ring(a,b,DartBoard.DoubleIn,1,band);
                dl.AddLine(At(a,DartBoard.OuterBull),At(a,1),0xc2ada99c,Math.Max(.8f,unit));
                string label=DartBoard.Clockwise[i].ToString();
                float font=Math.Clamp(radius*.12f,12*unit,25*unit);
                var labelSize=ImGui.CalcTextSize(label)*(font/ImGui.GetFontSize());
                dl.AddText(ImGui.GetFont(),font,At(middle,1.145)-labelSize*.5f,0xffebf0f3,label);
            }
            dl.AddCircleFilled(center,(float)DartBoard.OuterBull*radius,0xff548137,28);
            dl.AddCircleFilled(center,(float)DartBoard.Bull*radius,0xff4448c5,24);
            foreach(double r in new[]{DartBoard.Bull,DartBoard.OuterBull,DartBoard.TrebleIn,DartBoard.TrebleOut,DartBoard.DoubleIn,1d})
                dl.AddCircle(center,(float)r*radius,0xc2ada99c,100,Math.Max(.8f,unit));

            for(int i=0;i<marks.Count;i++)
            {
                var dart=marks[i];
                bool newest=i==marks.Count-1;
                float t=newest?Math.Clamp((Environment.TickCount64-flightStart)/255f,0,1):1;
                var hit=Point(dart.Landing);
                var tip=t>=1?hit:Vector2.Lerp(top+new Vector2(size.X*.51f,size.Y*.99f),hit,t*t*(3-2*t));
                DrawLodgedDart(dl,tip,radius,unit,i,t>=1);
                if(t>=1&&newest&&practice)
                {
                    dl.AddLine(Point(dart.Aim),hit,0xa0ffea94,1.2f*unit);
                    dl.AddCircle(Point(dart.Aim),5*unit,0xb0ffea94,16);
                }
            }
            // Keep the actual scoring point visible even when clustered shafts cross.
            for(int i=0;i<marks.Count;i++)
            {
                if(i==marks.Count-1&&Environment.TickCount64-flightStart<255) continue;
                var hit=Point(marks[i].Landing);
                float marker=Math.Clamp(radius*.013f,2.8f*unit,5.5f*unit);
                dl.AddCircleFilled(hit,marker+1.6f*unit,0xff15131b,20);
                dl.AddCircleFilled(hit,marker,DartInk(i),20);
                dl.AddCircleFilled(hit,Math.Max(1,marker*.32f),0xfff8f1df,12);
            }
            if(dartHeld||hover)
            {
                var p=dartHeld?Point(dartAim):ImGui.GetIO().MousePos;
                uint ink=dartHeld?CircuitCyan:0xffdde6eb;
                dl.AddCircle(p,7*unit,ink,20,1.4f*unit);
                dl.AddLine(p-new Vector2(10*unit,0),p+new Vector2(10*unit,0),ink);
                dl.AddLine(p-new Vector2(0,10*unit),p+new Vector2(0,10*unit),ink);
            }
        }
        finally { dl.PopClipRect(); }
        void Ring(double a,double b,double r0,double r1,uint color)
        {
            for(int n=0;n<8;n++)
            {
                double left=a+(b-a)*n/8,right=a+(b-a)*(n+1)/8;
                dl.AddQuadFilled(At(left,r0),At(left,r1),At(right,r1),At(right,r0),color);
            }
        }
    }

    private static uint DartInk(int index)=>index switch {0=>0xff6b83ff,1=>0xff86e2ff,_=>CircuitCyan};

    private static void DrawLodgedDart(ImDrawListPtr dl,Vector2 tip,float radius,float unit,int index,bool embedded)
    {
        float length=Math.Clamp(radius*.36f,36*unit,145*unit);
        float angle=index switch {0=>-.84f,1=>-.40f,_=>-1.22f};
        var d=new Vector2(MathF.Cos(angle),MathF.Sin(angle));
        var side=new Vector2(-d.Y,d.X);
        var shadow=new Vector2(2.4f,3.5f)*unit;
        Vector2 At(float along,float across=0)=>tip+(d*along+side*across)*length;
        void Bar(float a,float b,float r0,float r1,uint ink)
            =>dl.AddQuadFilled(At(a,-r0),At(b,-r1),At(b,r1),At(a,r0),ink);

        if(embedded)
        {
            dl.AddLine(tip+shadow,At(.99f)+shadow,0x860a0911,length*.07f);
            dl.AddTriangleFilled(At(.65f)+shadow,At(.98f,-.14f)+shadow,At(1.02f,.085f)+shadow,0x860a0911);
        }
        // Anchor the steel point at the hit. Volume comes from the dark rim
        // and a bright edge on the knurled barrel.
        Bar(0,.20f,.008f,.025f,0xff232129);
        dl.AddLine(At(.018f,-.005f),At(.20f,-.013f),0xffd1dbe3,Math.Max(1,length*.015f));
        Bar(.16f,.25f,.025f,.060f,0xff312c2a);
        Bar(.24f,.51f,.060f,.046f,0xff332921);
        Bar(.245f,.502f,.048f,.035f,0xff8ebbd5);
        for(int i=0;i<6;i++)
        {
            float x=.271f+i*.036f;
            dl.AddLine(At(x,-.037f),At(x+.018f,.034f),0xff655846,Math.Max(1,length*.009f));
        }
        dl.AddLine(At(.248f,-.037f),At(.495f,-.027f),0xffcbe5f1,Math.Max(1,length*.011f));
        Bar(.49f,.78f,.034f,.026f,0xff2b292e);
        dl.AddLine(At(.52f,-.017f),At(.78f,-.013f),0xffb0bac8,Math.Max(1,length*.012f));

        uint flight=DartInk(index);
        dl.AddQuadFilled(At(.67f,0),At(.87f,-.15f),At(1.025f,-.095f),At(1.02f,0),0xff221a21);
        dl.AddQuadFilled(At(.67f,0),At(1.02f,0),At(1.025f,.11f),At(.85f,.095f),0xff221a21);
        dl.AddQuadFilled(At(.72f,0),At(.879f,-.125f),At(1.00f,-.075f),At(.995f,0),flight);
        dl.AddQuadFilled(At(.72f,0),At(.995f,0),At(1.00f,.091f),At(.858f,.075f),0xff597184);
        dl.AddLine(At(.73f),At(.996f),0xffe9f1fa,Math.Max(1,length*.010f));
    }
}


