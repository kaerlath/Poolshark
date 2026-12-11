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
    private bool BowlingDuo=>bowlingOpponent!=0;
    private double bowlingCpuDue;
    private readonly Stopwatch bowlingClock=Stopwatch.StartNew();
    private double bowlingSince, bowlSentAt;
    private long seenBowl=-1, sentBowlSeq=-1;
    private string seenBowlRoom="";
    private float bowlingBoard, bowlingTarget, bowlingHook;
    private BowlingCard[] bowlingCards=[new(),new()];
    private BowlingRoll? bowlingRoll;
    private int bowlingPlayer, bowlingBefore;
    private bool bowlingAnimating;
    private double BowlingTime=>bowlingClock.Elapsed.TotalSeconds;

    private void ResetBowling()
    {
        bowlingCards=[new(),new()]; bowlingPlayer=0; bowlingRoll=null;
        bowlingCpuDue=0; bowlingFeedback=""; bowlingAnimating=bowlingMeter=bowlingRelease=bowlingDrag=false; bowlingBoard=bowlingTarget=bowlingHook=0;
    }

    private string BowlingPlayer(int seat)=>bowlingOpponent<2?$"Player {seat+1}":seat==0?"You":$"CPU ({(ComputerSkill)(bowlingOpponent-2)})";

    private void StartBowlingRoll(BowlingCard card,ComputerBowl shot)
    {
        bowlingBefore=card.Standing;
        bowlingRoll=shot.Release(bowlingBefore);
        bowlingSince=BowlingTime;
        bowlingAnimating=true;
        bowlingMeter=bowlingRelease=bowlingDrag=false;
        bowlingCpuDue=0;
    }

    private void DrawBowling(float unit,TableFrame? live=null)
    {
        var net=live?.Bowling;
        DisplayHeading(net is null?"BOWLING  /  AFTER HOURS":"BOWLING  /  ONLINE");
        if(net is null)
        {
            if(ImGui.Button("New game##bowling")) ResetBowling();
            ImGui.SameLine();
            if(PickArcadeOpponent("bowling-cpu",ref bowlingOpponent,true,unit)) ResetBowling();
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
                    bowlingRoll=replay.Shot.Release(replay.Standing);
                    bowlingSince=BowlingTime-replay.ElapsedMs/1000d;
                    seenBowl=replay.Number;
                }
            }
            else bowlingAnimating=false;
            if(live!.Tournament&&!net.Complete) DrawForfeit();
            if(online.Seat<0) DrawWatcherActions();
            if(!online.Connected&&seats.Find(url,room) is { } saved&&ImGui.SmallButton("Reconnect to seat"))
            {
                seenBowl=-1; ConnectSeat(saved,true);
            }
            if(net.Complete&&live is {Tournament:false,Session:{ } session}&&online.Seat>=0&&online.Connected)
            {
                bool ready=session.ReadySeats.Contains(online.Seat);
                if(ImGui.Button(ready?"Cancel ready":"Ready for another game"))
                    online.Send(new(ready?"unready-rack":"ready-rack",session.Rack));
                ImGui.SameLine();
                ImGui.TextDisabled($"Ready {session.ReadySeats.Length}/{live.Options.SeatsRequired}");
            }
        }
        var card=bowlingCards[bowlingPlayer];
        var roll=bowlingRoll;
        double elapsed=BowlingTime-bowlingSince;
        if(net is null&&bowlingAnimating&&roll is not null&&elapsed>=(roll.Frames.Length-1)*BowlingLane.ReplayStep+.45)
        {
            card.Roll(roll.Fallen);
            bowlingAnimating=false;
            if(BowlingDuo&&(card.Complete||card.Standing==BowlingCard.FullRack)
                &&(card.Complete||card.Rolls(card.Frame).Count==0)&&!bowlingCards[1-bowlingPlayer].Complete)
                bowlingPlayer=1-bowlingPlayer;
            card=bowlingCards[bowlingPlayer];
        }
        bool cpu=net is null&&bowlingOpponent>=2&&bowlingPlayer==1&&!card.Complete;
        if(cpu&&!bowlingAnimating)
        {
            if(bowlingCpuDue==0) bowlingCpuDue=BowlingTime+.75;
            if(BowlingTime>=bowlingCpuDue)
            {
                var plan=ArcadeOpponents.Bowling((ComputerSkill)(bowlingOpponent-2),card.Standing,Random.Shared);
                StartBowlingRoll(card,plan);
                roll=bowlingRoll; elapsed=0;
            }
        }
        var done=net?.Complete??(bowlingCards[0].Complete&&(!BowlingDuo||bowlingCards[1].Complete));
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
        else if(done && BowlingDuo)
        {
            int a=bowlingCards[0].TotalThrough(9)??0, b=bowlingCards[1].TotalThrough(9)??0;
            ImGui.TextUnformatted(a==b?"Game over · Tie":$"Game over · {BowlingPlayer(a>b?0:1)} wins");
        }
        else ImGui.TextUnformatted(done?"Game complete":$"{BowlingPlayer(bowlingPlayer)} · Frame {card.Frame+1}");
        if(ImGui.BeginTable("##bowling-score",11,ImGuiTableFlags.Borders))
        {
            for(int row=0;row<(net?.Rolls.Length??(BowlingDuo?2:1));row++)
            {
                ImGui.TableNextRow(); ImGui.TableNextColumn(); ImGui.TextUnformatted(net is not null?$"{(live!.Options.TeamPlay?$"T{row%2+1} · ":"")}{SeatName(live,row)}":bowlingOpponent>=2?(row==0?"YOU":"CPU"):$"P{row+1}");
                for(int f=0;f<10;f++)
                {
                    ImGui.TableNextColumn();
                    IReadOnlyList<int> r=net?.Rolls[row][f]??bowlingCards[row].Rolls(f);
                    var marks=string.Concat(r.Select((n,i)=>n==10?"X":i>0&&r[i-1]!=10&&r[i-1]+n==10&&(i==1||r[0]==10)?"/":n==0?"–":n.ToString()));
                    ImGui.TextUnformatted(r.Count==0?$"{f+1}":marks);
                    ImGui.TextDisabled((net is null?bowlingCards[row].TotalThrough(f):net.Totals[row][f])?.ToString()??" ");
                }
            }
            ImGui.EndTable();
        }
        ImGui.BeginDisabled(bowlingAnimating||done||cpu||!canAct);
        ImGui.SetNextItemWidth(130*unit);
        if(ImGui.SliderFloat("Hook",ref bowlingHook,-1,1,"%+.2f")) bowlingMeter=bowlingRelease=false;
        ImGui.SameLine();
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
                    StartBowlingRoll(card,new(bowlingBoard,release.Target,bowlingHook,bowlingPower));
                    localBowlCenter=BowlingRelease.NextCenter(localBowlCenter,Random.Shared);
                }
                else if(online.Send(new("bowl",live!.Seq,Bowl:new(bowlingBoard,bowlingTarget,bowlingHook,bowlingPower,meter,legacy?null:reverse))))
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
        Strip(-.64f,.64f,-1.35f,BowlingLane.End,0xff211b18);
        for(int i=0;i<39;i++)
            Strip(-.527f+i*1.054f/39,-.527f+(i+1)*1.054f/39,-1.35f,BowlingLane.End,
                i%3==0?0xff7295c2:i%3==1?0xff7fa3ce:0xff769ac8);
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
        // Profile samples describe a rounded head, narrow banded neck, and flared belly.
        for(int i=9;i>=0;i--)
        {
            if(((pose.HasValue?bowlingBefore:net?.Standing??card.Standing)&(1<<i))==0) continue;
            var home=BowlingLane.Pin(i);
            var p=pose is { } current&&nextPose is { } next?Vector2.Lerp(current.Pins[i],next.Pins[i],blend):home;
            var foot=At(p.X,p.Y);
            var delta=p-home;
            var tilt=Math.Clamp((delta.Length()-.012f)/.11f,0,1);
            var direction=At(p.X+delta.X,p.Y+delta.Y)-foot;
            direction=direction.LengthSquared()>.01f?Vector2.Normalize(direction):Vector2.UnitX;
            var up=Vector2.Lerp(-Vector2.UnitY,direction,tilt);
            up=up.LengthSquared()>.01f?Vector2.Normalize(up):-Vector2.UnitY;
            var axis=up*pinH*(1-tilt*.22f);
            var side=new Vector2(-up.Y,up.X);
            Vector2 PinEdge(int k,float width)=>foot+axis*(k/12f)+side*(pinH*PinProfile[k]*width);
            dl.AddLine(foot+new Vector2(2,2)*unit,foot+axis*.88f+new Vector2(2,2)*unit,0x79403830,pinH*.25f);
            for(int k=0;k<12;k++)
            {
                bool band=k is 6 or 8;
                dl.AddQuadFilled(PinEdge(k,-1),PinEdge(k+1,-1),PinEdge(k+1,1),PinEdge(k,1),band?0xff3f35c9:0xffdadfe2);
                dl.AddQuadFilled(PinEdge(k,-.74f),PinEdge(k+1,-.74f),PinEdge(k+1,.46f),PinEdge(k,.46f),band?0xff5450f8:0xfff5f9fd);
            }
        }
        var ball=pose is { } first&&nextPose is { } second?Vector2.Lerp(first.Ball,second.Ball,blend):new Vector2(bowlingBoard,-.35f);
        float radius=Math.Clamp(half*.073f*(1-.66f*Math.Clamp(ball.Y/BowlingLane.End,0,1)),4*unit,22*unit);
        var spot=At(ball.X,ball.Y);
        dl.AddCircleFilled(spot+new Vector2(2,3)*unit,radius,0xff624538);
        dl.AddCircleFilled(spot,radius,0xffbb563f);
        var stripe=spot+new Vector2(MathF.Sin(ball.Y/.108f)*radius*.5f,-radius*.26f);
        dl.AddCircleFilled(stripe,radius*.24f,0xfff2d1a2);
    }
}



