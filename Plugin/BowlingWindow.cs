using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private static readonly float[] PinProfile=[.090f,.119f,.153f,.169f,.152f,.116f,.078f,.063f,.068f,.092f,.093f,.072f,.012f];
    private bool bowlingMode, bowlingMeter, bowlingRelease, bowlingDrag;
    private float bowlingPower, localBowlCenter=BowlingRelease.NextCenter(.5f,Random.Shared);
    private string bowlingFeedback="";
    private int bowlingOpponent;
    private double bowlingCpuDue;
    private readonly Stopwatch bowlingClock=Stopwatch.StartNew();
    private double bowlingSince, bowlSentAt;
    private long seenBowl=-1, sentBowlSeq=-1;
    private string seenBowlRoom="";
    private float bowlingBoard, bowlingTarget, bowlingHook;
    private BowlingRoll? bowlingRoll;
    private int bowlingPlayer, bowlingBefore;
    private bool bowlingAnimating;
    private double BowlingTime=>bowlingClock.Elapsed.TotalSeconds;

    private void ResetBowling()
    {
        localLane=new(localMode==BowlMode.Baker?BowlingFormat.Teams2:localMode==BowlMode.Elimination?BowlingFormat.Singles4:BowlingFormat.Singles2,mode:localMode,solo:bowlingOpponent==0);
        bowlingPlayer=0;bowlingRoll=null;bowlBanner="";lastDeck=-100;
        bowlingCpuDue=0; bowlingFeedback=""; bowlingAnimating=bowlingMeter=bowlingRelease=bowlingDrag=false; bowlingBoard=bowlingTarget=bowlingHook=0;
    }

    private string BowlingPlayer(int seat)=>bowlingOpponent<2?$"Player {seat+1}":seat==0?"You":$"CPU {seat}";
    private void StartBowlingRoll(ComputerBowl shot)
    {
        bowlingBefore=localLane.Standing;
        lastDelivery=shot;soundStage=0;
        bowlingRoll=shot.Release(bowlingBefore);
        localLane.Track(bowlingRoll);
        bowlingSince=BowlingTime;
        bowlingAnimating=true;
        bowlingMeter=bowlingRelease=bowlingDrag=false;
        bowlingCpuDue=0;
    }

    private void DrawBowling(float unit,TableFrame? live=null)
    {
        var net=live?.Bowling;
        if(net==null&&!string.IsNullOrEmpty(seenBowlRoom)){seenBowlRoom="";ResetBowling();}
        DisplayHeading(net is null?"BOWLING  /  AFTER HOURS":"BOWLING  /  ONLINE");
        if(net is null)
        {
            if(ImGui.Button("New game##bowling")) ResetBowling();
            ImGui.SameLine();
            LaneControls(unit);
        }
        else
        {
            if(seenBowlRoom!=room)
            {
                ResetBowling(); seenBowlRoom=room; seenBowl=sentBowlSeq=-1;
            }
            if(net.Replay is { } replay)
            {
                if(seenBowl!=replay.Number)
                {
                    bowlingAnimating=true; bowlingMeter=bowlingRelease=bowlingDrag=false;
                    bowlingBefore=replay.Standing;
                    lastDelivery=replay.Shot;soundStage=0;
                    bowlingRoll=replay.Shot.Release(replay.Standing);
                    bowlingSince=BowlingTime-replay.ElapsedMs/1000d;
                    seenBowl=replay.Number;
                }
            }
            else {
                if(bowlingAnimating){lastDeck=BowlingTime;bowlBanner=net.Announcement;}
                bowlingAnimating=false;
            }
            if(live!.Tournament&&!net.Complete) DrawForfeit();
            if(online.Seat<0) DrawWatcherActions();
            if(net.Complete&&live is {Tournament:false,Session:{ } session}&&online.Seat>=0&&online.Connected)
            {
                bool ready=session.ReadySeats.Contains(online.Seat);
                if(ImGui.Button(ready?"Cancel ready":"Ready for another game"))
                    online.Send(new(ready?"unready-rack":"ready-rack",session.Rack));
                ImGui.SameLine();
                ImGui.TextDisabled($"Ready {session.ReadySeats.Length}/{live.Options.SeatsRequired}");
            }
        }
        var mode=live?.Options.LaneMode??localMode;
        var oil=live?.Options.Oil??localOil;
        var style=live?.Options.Lane??settings.BowlingLaneStyle;
        bool cosmic=mode==BowlMode.Cosmic;
        var roll=bowlingRoll;
        double elapsed=BowlingTime-bowlingSince;
        if(net is null&&bowlingAnimating&&roll is not null&&elapsed>=(roll.Frames.Length-1)*BowlingLane.ReplayStep+.95){
            localLane.Roll(roll.Fallen);
            bowlingAnimating=false;lastDeck=BowlingTime;bowlBanner=localLane.Announcement;
        }
        var frame=net??localLane.Snapshot(null);
        bowlingPlayer=frame.Shooter;
        bool done=frame.Complete;
        bool cpu=net is null&&bowlingOpponent>=2&&bowlingPlayer!=0&&!done;
        if(cpu&&!bowlingAnimating){
            if(bowlingCpuDue==0)bowlingCpuDue=BowlingTime+1.65;
            if(BowlingTime>=bowlingCpuDue){
                var plan=ArcadeOpponents.PlanLane(bowlingOpponent-2,frame.Standing,Random.Shared,oil,localLane.Wear,frame.TargetMask);
                StartBowlingRoll(plan);roll=bowlingRoll;elapsed=0;bowlingFeedback="";
            }
        }
        bool canAct=net is null||online.Connected&&live!.Session?.WaitingForPlayers!=true&&online.Seat==net.Shooter&&
            (sentBowlSeq!=live.Seq||BowlingTime-bowlSentAt>2);
        if(net is not null)
        {
            if(done) ImGui.TextUnformatted(net.Winner is int winner?
                (live!.Options.TeamPlay?$"Team {winner+1} wins":$"{SeatName(live!,winner)} wins"):"Game tied");
            else ImGui.TextUnformatted(!online.Connected?"Disconnected":live!.Session?.WaitingForPlayers==true?
                "Waiting for all seats to connect":$"{SeatName(live!,net.Shooter)} · Frame {net.Frame+1}");
            if(live!.Options.TeamPlay) ImGui.TextUnformatted($"Team 1  {net.Scores[0]}     Team 2  {net.Scores[1]}");
            DrawDartFeedButton(unit);
        }
        else ImGui.TextUnformatted(done?(frame.Winner is int victor?mode==BowlMode.Baker?$"Team {victor+1} wins":$"{BowlingPlayer(victor)} wins":"Tie game"):$"{BowlingPlayer(bowlingPlayer)} · Frame {frame.Frame+1}");
        DrawLaneScore(frame,mode,live,unit);
        if(net==null){
            ImGui.Checkbox("Ghost trail",ref ghost);ImGui.SameLine();ImGui.Checkbox("Preview",ref guide);ImGui.SameLine();
        }
        ImGui.Checkbox("Impact replay",ref closeup);ImGui.SameLine();
        ImGui.TextUnformatted($"{LaneLabel(mode)} · {oil} oil · {settings.BowlingBall} · Board {20+bowlingBoard*39/1.054f:0.0} to {20+bowlingTarget*39/1.054f:0.0}");
        ImGui.BeginDisabled(bowlingAnimating||done||cpu||!canAct);
        ImGui.SetNextItemWidth(130*unit);
        if(ImGui.SliderFloat("Hook",ref bowlingHook,-1,1,"%+.2f")) bowlingMeter=bowlingRelease=false;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(94*unit);if(ImGui.SliderFloat("Spin",ref spinRate,0,1.5f,"%.2f"))bowlingMeter=bowlingRelease=false;
        ImGui.SameLine();
        float hook=settings.LeftBowl?-bowlingHook:bowlingHook;
        double meterTime=Math.Max(0,BowlingTime-bowlingSince);
        bool legacy=net is not null&&net.ReleaseCenter is null;
        var sweep=BowlingRelease.Sweep(meterTime);
        float center=net is null?localBowlCenter:net.ReleaseCenter??.5f;
        bool reverse=!legacy&&sweep.Reverse;
        float phase=(float)(meterTime/1.1%2);
        float meter=bowlingRelease?(legacy?(float)(meterTime/BowlingRelease.CrossingSeconds%1):sweep.Marker):bowlingMeter?1-Math.Abs(phase-1):0;
        if(ImGui.Button(bowlingRelease?"Time release":bowlingMeter?"Lock power":"Start power meter"))
        {
            if(bowlingRelease)
            {
                var release=BowlingRelease.Resolve(bowlingTarget,meter,center,reverse);
                bowlingFeedback=release.Feedback;
                if(net is null)
                {
                    StartBowlingRoll(new(bowlingBoard,release.Target,hook,bowlingPower,settings.BowlingBall,oil,Convert.ToHexString(localLane.Wear),spinRate,settings.BowlingSkin));
                    localBowlCenter=BowlingRelease.NextCenter(localBowlCenter,Random.Shared);
                }
                else if(online.Send(new("bowl",live!.Seq,Bowl:new(bowlingBoard,bowlingTarget,hook,bowlingPower,meter,legacy?null:reverse,settings.BowlingBall,spinRate,settings.BowlingSkin))))
                { sentBowlSeq=live.Seq; bowlSentAt=BowlingTime; }
                bowlingMeter=bowlingRelease=false;
                bowlingBoard=bowlingTarget=bowlingHook=0;
            }
            else if(bowlingMeter)
            {
                bowlingPower=meter; bowlingRelease=true; bowlingSince=BowlingTime;
                center=net is null?localBowlCenter:net.ReleaseCenter??.5f;
                meter=0;
            }
            else
            {
                bowlingMeter=true; bowlingSince=BowlingTime; bowlingFeedback="";
            }
        }
        ImGui.SameLine();
        if(bowlingRelease)
        {
            var meterSize=new Vector2(130*unit,ImGui.GetFrameHeight());
            ImGui.Dummy(meterSize);
            var o=ImGui.GetItemRectMin(); var d=ImGui.GetWindowDrawList();
            d.AddRectFilled(o,o+meterSize,0xff312920,3*unit);
            float w=BowlingRelease.CleanHalfWidth;
            d.AddRectFilled(o+new Vector2(meterSize.X*(center-w),0),o+new Vector2(meterSize.X*(center+w),meterSize.Y),0xff579644);
            var mark=o+new Vector2(meterSize.X*meter,0);
            d.AddLine(mark,mark+new Vector2(0,meterSize.Y),0xfff5f6ef,2*unit);
        }
        else ImGui.ProgressBar(meter,new(108*unit,0),bowlingMeter?$"{meter:P0}":"Power");
        ImGui.EndDisabled();
        ImGui.TextDisabled(bowlingRelease?$"Power {bowlingPower:P0} · Click when the marker crosses green":
            $"Drag the ball sideways to set release · Click near the arrows to aim{(roll is null?"":$"     {bowlingFeedback}  {roll.ReleaseMph:0.0} mph")}");
        var size=ImGui.GetContentRegionAvail();
        size.Y=Math.Max(100*unit,size.Y);
        var origin=ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##bowling-lane",size);
        var dl=ImGui.GetWindowDrawList();
        var half=Math.Min(size.X*.40f,size.Y*.78f);
        var cx=origin.X+size.X*.5f;
        Vector2 At(float x,float y)
        {
            var f=Math.Clamp((y+1.35f)/(BowlingLane.End+1.35f),0,1);
            return new(cx+x*half*(1-.68f*f)/.61f,origin.Y+size.Y*(.96f-.84f*f));
        }
        if(!ImGui.IsMouseDown(ImGuiMouseButton.Left)||bowlingAnimating||done||cpu||!canAct) bowlingDrag=false;
        if(!bowlingAnimating&&!done&&!cpu&&canAct&&ImGui.IsItemClicked())
        {
            var m=ImGui.GetIO().MousePos;
            if(m.Y>=At(0,1.05f).Y) bowlingDrag=true;
            else if(Math.Abs(m.Y-At(0,BowlingLane.Arrows).Y)<size.Y*.10f)
            {
                bowlingTarget=Math.Clamp((m.X-cx)*.61f/(At(.61f,BowlingLane.Arrows).X-cx),-.49f,.49f);
                bowlingMeter=bowlingRelease=false;
            }
        }
        if(bowlingDrag)
        {
            var x=ImGui.GetIO().MousePos.X;
            if(float.IsFinite(x)) bowlingBoard=Math.Clamp((x-cx)*.61f/(At(.61f,-.35f).X-cx),-.49f,.49f);
            bowlingMeter=bowlingRelease=false;
        }
        void Strip(float left,float right,float near,float far,uint color)=>
            dl.AddQuadFilled(At(left,near),At(right,near),At(right,far),At(left,far),color);
        dl.PushClipRect(origin,origin+size,true);
        dl.AddRectFilled(origin,origin+size,cosmic?0xff28132a:0xff251a16,9*unit);
        uint trim=cosmic?0xfff066fe:style==LaneStyle.Aurora?0xff98ffc5:0xffffe59a;
        for(int side=-1;side<=1;side+=2){
            for(int j=1;j<=6;j++){
                var c=At(.77f*side,j*3);
                float l=half*(.066f-j*.006f);
                dl.AddCircleFilled(c,l*2,0x1fffffaf);
                dl.AddQuadFilled(c-new Vector2(0,l*1.8f),c+new Vector2(l,0),c+new Vector2(0,l*1.8f),c-new Vector2(l,0),trim);
                dl.AddTriangleFilled(c-new Vector2(0,l*1.8f),c+new Vector2(l,0),c,0x99ffffff);
            }
            dl.AddLine(At(.65f*side,-1),At(.65f*side,19),Gold,3*unit);
            dl.AddLine(At(.609f*side,-1),At(.609f*side,19),trim,2*unit);
        }
        Strip(-.64f,.64f,-1.35f,BowlingLane.End,0xff211b18);
        for(int i=0;i<39;i++)
            Strip(-.527f+i*1.054f/39,-.527f+(i+1)*1.054f/39,-1.35f,BowlingLane.End,
                (cosmic?0xff56253bu:style switch {LaneStyle.Walnut=>0xff305586u,LaneStyle.Midnight=>0xff573a28u,LaneStyle.Aurora=>0xff62542bu,_=>0xff719dc9u})+(uint)(i*13%5)*0x030303u);
        for(int i=0;i<5;i++)Strip(-.527f,.527f,3*i+2,3*i+2.52f,0x13fffffe);
        for(int i=-19;i<=19;i+=38)dl.AddLine(At(i*.0275f,-1),At(i*.0275f,19),trim,2*unit);
        for(int i=-3;i<=3;i++)
            PokerLabel(dl,(20+i*5).ToString(),At(i*.135f,-.92f),Math.Clamp(half*.038f,10*unit,18*unit),cosmic||style!=LaneStyle.Crystal?0xffffffff:0xff2a2218);
        for(int i=-4;i<=4;i++)
        {
            var dot=At(i*.105f,-.72f);
            dl.AddCircleFilled(dot,2.6f*unit,0xff69554b);
        }
        dl.AddLine(At(-.527f,0),At(.527f,0),0xff322420,2*unit);
        for(int i=-3;i<=3;i++)
        {
            float x=i*.135f,y=BowlingLane.Arrows-Math.Abs(i)*.12f;
            dl.AddTriangleFilled(At(x,y+.15f),At(x-.018f,y-.11f),At(x+.018f,y-.11f),0xff4d3d33);
        }
        if(!bowlingAnimating&&!done&&!cpu&&canAct)
        {
            void Trace(BowlingRoll trail,uint ink){
                for(int j=1;j<trail.Frames.Length;j+=3){
                    var p1=trail.Frames[j-1].Ball;var p2=trail.Frames[Math.Min(j+2,trail.Frames.Length-1)].Ball;
                    if(p2.Y>BowlingLane.Deck)break;
                    dl.AddLine(At(p1.X,p1.Y),At(p2.X,p2.Y),ink,2*unit);
                }
            }
            if(net==null&&ghost&&roll!=null)Trace(roll,0x80ffffff);
            if(net==null&&guide)Trace(BowlingLane.Throw(bowlingBoard,bowlingTarget,hook,bowlingRelease?bowlingPower:bowlingMeter?meter:.8f,frame.Standing,settings.BowlingBall,oil,frame.Wear,spinRate,true),0xff61fafa);
            dl.AddLine(At(bowlingBoard,0),At(bowlingTarget,BowlingLane.Arrows),0xffeaffac,1.5f*unit);
            dl.AddCircleFilled(At(bowlingTarget,BowlingLane.Arrows),4*unit,0xffeaffac);
        }
        BowlingPose? pose=null, nextPose=null;
        float blend=0;
        if(bowlingAnimating&&roll is not null)
        {
            float sample=Math.Clamp((float)(elapsed/BowlingLane.ReplayStep),0,roll.Frames.Length-1);
            int index=(int)sample;
            pose=roll.Frames[index];
            nextPose=roll.Frames[Math.Min(index+1,roll.Frames.Length-1)];
            blend=sample-index;
        }
        float pinH=Math.Clamp(half*.145f,15*unit,52*unit);
        var deckL=At(-.68f,BowlingLane.End); var deckR=At(.68f,BowlingLane.End);
        var back=new Vector2(deckL.X,Math.Max(origin.Y,deckL.Y-pinH*1.18f));
        dl.AddRectFilled(back,deckR,0xff25221e,3*unit);
        dl.AddLine(back,new(deckR.X,back.Y),0xffb49561,2*unit);
        float rackTime=bowlingAnimating&&roll!=null?(float)(elapsed-(roll.Frames.Length-1)*BowlingLane.ReplayStep):-1;
        if(bowlingAnimating&&roll!=null)LaneAudio((int)(elapsed/BowlingLane.ReplayStep),roll);
        dl.AddLine(back,new(deckR.X,back.Y),trim,3*unit);
        bool lowerRack=rackTime>.55f&&roll!=null;
        int descending=0;
        if(lowerRack){
            int leave=bowlingBefore&~(roll?.Fallen??0);
            bool newRack=leave==0||mode is BowlMode.Elimination or BowlMode.Precision or BowlMode.Drills||
                mode==BowlMode.NoTap&&bowlingBefore==1023&&BitOperations.PopCount((uint)leave)==1||
                mode!=BowlMode.SpareChallenge&&frame.Rolls[mode==BowlMode.Baker?bowlingPlayer%2:bowlingPlayer][Math.Min(frame.Frame,9)].Length==1&&frame.Frame<9;
            descending=mode==BowlMode.Drills?bowlingBefore:newRack?1023:leave;
        }
        for(int i=9;i>=0;i--){
            if(((lowerRack?descending:pose.HasValue?bowlingBefore:frame.Standing)&(1<<i))==0) continue;
            var home=BowlingLane.Pin(i);
            var p=pose is { } current&&nextPose is { } next?Vector2.Lerp(current.Pins[i],next.Pins[i],blend):home;
            var foot=At(p.X,p.Y);
            bool removed=roll!=null&&(roll.Fallen&(1<<i))!=0;
            if(rackTime>.48f&&removed&&!lowerRack)continue;
            Vector2 tiltAxis=pose?.Lean is {} a&&nextPose?.Lean is {} b?Vector2.Lerp(a[i],b[i],blend):Vector2.Zero;
            if(lowerRack){foot=At(home.X,home.Y);tiltAxis=Vector2.Zero;removed=false;}
            float tilt=Math.Min(1,tiltAxis.Length());
            var up=new Vector2(tiltAxis.X,-MathF.Sqrt(Math.Max(0,1-tilt*tilt))-tiltAxis.Y*.41f);
            if(rackTime>=0){
                if(removed)foot.Y-=Math.Clamp((rackTime-.18f)/.3f,0,1)*pinH;
                else foot.Y-=MathF.Sin(Math.Min(1,rackTime/.95f)*MathF.PI)*pinH*.42f;
            }
            if((frame.TargetMask&(1<<i))!=0)dl.AddCircleFilled(foot-new Vector2(0,pinH*.5f),pinH*.52f,0x66ffcd36);
            dl.AddLine(foot,foot+new Vector2(0,pinH*.48f),0x38fffcfa,pinH*.18f);
            var axis=up*pinH*(1-tilt*.22f);
            var side=new Vector2(-up.Y,up.X);
            Vector2 PinEdge(int k,float width)=>foot+axis*(k/12f)+side*(pinH*PinProfile[k]*width);
            dl.AddLine(foot+new Vector2(2,2)*unit,foot+axis*.88f+new Vector2(2,2)*unit,0x79403830,pinH*.25f);
            for(int k=0;k<12;k++)
            {
                bool band=k is 6 or 8;
                dl.AddQuadFilled(PinEdge(k,-1),PinEdge(k+1,-1),PinEdge(k+1,1),PinEdge(k,1),band?0xff3f35c9:0xffdadfe2);
                dl.AddQuadFilled(PinEdge(k,-.74f),PinEdge(k+1,-.74f),PinEdge(k+1,.46f),PinEdge(k,.46f),band?0xff5450f8:(frame.TargetMask&(1<<i))!=0?Gold:0xfff5f9fd);
            }
        }
        var ball=pose is { } first&&nextPose is { } second?Vector2.Lerp(first.Ball,second.Ball,blend):new Vector2(bowlingBoard,-.35f);
        float radius=Math.Clamp(half*.073f*(1-.66f*Math.Clamp(ball.Y/BowlingLane.End,0,1)),4*unit,22*unit);
        var spot=At(ball.X,ball.Y);
        var skin=pose.HasValue?lastDelivery.Skin:settings.BowlingSkin;
        if(ball.Y<BowlingLane.End)
            PaintBall(dl,spot,radius,skin,(pose?.Rotation??0)+(skin is BowlSkin.Lightning or BowlSkin.Flame?(float)BowlingTime*6:0));
        if(rackTime>=0){
            float y=At(0,18+Math.Clamp((rackTime-.18f)/.37f,0,1)*1.55f).Y;
            dl.AddRectFilled(new(deckL.X,y-4*unit),new(deckR.X,y+4*unit),0xff291c14);
            dl.AddLine(new(deckL.X,y),new(deckR.X,y),trim,2*unit);
            float lift=MathF.Sin(Math.Min(1,rackTime/.95f)*MathF.PI);
            dl.AddRectFilled(back-new Vector2(0,5*unit),new(deckR.X,back.Y+pinH*.4f*(1-lift)),Gold);
        }
        float spacing=Math.Clamp(half*.055f,9*unit,22*unit);
        var diagram=origin+new Vector2(size.X-spacing*2.6f,spacing);
        for(int i=0;i<10;i++){
            var pin=BowlingLane.Pin(i);
            var dot=diagram+new Vector2(pin.X/.305f,3-(pin.Y-BowlingLane.Deck)/.264f)*spacing;
            bool standing=(frame.Standing&(1<<i))!=0;
            dl.AddCircleFilled(dot,spacing*.46f,!standing?0xff514438:(frame.TargetMask&(1<<i))!=0?Gold:0xfffef7ea,20);
            if(standing)PokerLabel(dl,(i+1).ToString(),dot,spacing*.60f,0xff242016);
        }
        if(roll!=null&&roll.Contact>=0&&closeup&&rackTime>=0){
            float wide=Math.Min(size.X*.32f,size.Y*.6f);
            var c=origin+new Vector2(wide*.57f,size.Y*.45f);
            var p=roll.Frames[Math.Clamp(roll.Contact-8+(int)(rackTime*36),0,roll.Frames.Length-1)];
            dl.AddRectFilled(c-new Vector2(wide*.5f),c+new Vector2(wide*.5f),0xeb281c19,6*unit);
            dl.AddRect(c-new Vector2(wide*.5f),c+new Vector2(wide*.5f),Gold,6*unit);
            PokerLabel(dl,"IMPACT   /   REPLAY",c-new Vector2(0,wide*.41f),wide*.072f,Gold);
            Vector2 Zoom(Vector2 x)=>c+new Vector2(x.X,18.76f-x.Y)*wide*.55f;
            for(int j=0;j<10;j++)if((bowlingBefore&(1<<j))!=0){
                var x=Zoom(p.Pins[j]);var end=x+new Vector2(p.Lean![j].X,-p.Lean[j].Y)*wide*.1f;
                dl.AddLine(x,end,0xffece8ff,wide*.053f);
                dl.AddCircleFilled(end,wide*.032f,0xffffffff);
                dl.AddCircle(end,wide*.022f,0xff4234df,16,wide*.009f);
            }
            if(Math.Abs(p.Ball.Y-18.76f)<.76f)PaintBall(dl,Zoom(p.Ball),wide*.059f,skin,p.Rotation);
        }
        if(!bowlingAnimating&&bowlBanner.Length>0&&BowlingTime-lastDeck<1.6){
            var c=origin+size*.5f;
            var ext=new Vector2(Math.Min(size.X*.48f,275*unit),36*unit);
            dl.AddRectFilled(c-ext,c+ext,0xef211319,10*unit);
            dl.AddRect(c-ext,c+ext,Gold,10*unit,0,2*unit);
            PokerLabel(dl,bowlBanner,c,Math.Min(34*unit,ext.X*2/Math.Max(5,bowlBanner.Length)*1.48f),Gold);
            if(bowlBanner.Contains("STRIKE")||bowlBanner=="PERFECT GAME!"||bowlBanner=="TURKEY!")
                for(int k=0;k<46;k++){
                    var q=new Vector2(MathF.Sin(k*2.4f),MathF.Cos(k*2.4f));
                    dl.AddCircleFilled(c+q*(float)(BowlingTime-lastDeck)*unit*(130+k*4),3*unit,k%2==0?trim:Gold);
                }
        }
        dl.PopClipRect();
    }
}




