using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private bool bowlingMode, bowlingMeter;
    private int bowlingOpponent;
    private bool BowlingDuo=>bowlingOpponent!=0;
    private double bowlingCpuDue;
    private readonly Stopwatch bowlingClock=Stopwatch.StartNew();
    private double bowlingSince;
    private float bowlingBoard, bowlingTarget, bowlingHook;
    private BowlingCard[] bowlingCards=[new(),new()];
    private BowlingRoll? bowlingRoll;
    private int bowlingPlayer, bowlingBefore;
    private bool bowlingAnimating;
    private double BowlingTime=>bowlingClock.Elapsed.TotalSeconds;

    private void ResetBowling()
    {
        bowlingCards=[new(),new()]; bowlingPlayer=0; bowlingRoll=null;
        bowlingCpuDue=0; bowlingAnimating=bowlingMeter=false; bowlingBoard=bowlingTarget=bowlingHook=0;
    }

    private string BowlingPlayer(int seat)=>bowlingOpponent<2?$"Player {seat+1}":seat==0?"You":$"CPU ({(ComputerSkill)(bowlingOpponent-2)})";

    private void StartBowlingRoll(BowlingCard card,ComputerBowl shot)
    {
        bowlingBefore=card.Standing;
        bowlingRoll=shot.Release(bowlingBefore);
        bowlingSince=BowlingTime;
        bowlingAnimating=true;
        bowlingMeter=false;
        bowlingCpuDue=0;
    }

    private void DrawBowling(float unit)
    {
        DisplayHeading("BOWLING  /  AFTER HOURS");
        if(ImGui.Button("New game##bowling")) ResetBowling();
        ImGui.SameLine();
        if(PickArcadeOpponent("bowling-cpu",ref bowlingOpponent,true,unit)) ResetBowling();
        ImGui.SameLine();
        ImGui.TextDisabled("Tester preview · ten-pin");
        var card=bowlingCards[bowlingPlayer];
        var roll=bowlingRoll;
        double elapsed=BowlingTime-bowlingSince;
        if(bowlingAnimating&&roll is not null&&elapsed>=(roll.Frames.Length-1)*BowlingLane.ReplayStep+.45)
        {
            card.Roll(roll.Fallen);
            bowlingAnimating=false;
            if(BowlingDuo&&(card.Complete||card.Standing==BowlingCard.FullRack)
                &&(card.Complete||card.Rolls(card.Frame).Count==0)&&!bowlingCards[1-bowlingPlayer].Complete)
                bowlingPlayer=1-bowlingPlayer;
            card=bowlingCards[bowlingPlayer];
        }
        bool cpu=bowlingOpponent>=2&&bowlingPlayer==1&&!card.Complete;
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
        var done=bowlingCards[0].Complete&&(!BowlingDuo||bowlingCards[1].Complete);
        if(done && BowlingDuo)
        {
            int a=bowlingCards[0].TotalThrough(9)??0, b=bowlingCards[1].TotalThrough(9)??0;
            ImGui.TextUnformatted(a==b?"Game over · Tie":$"Game over · {BowlingPlayer(a>b?0:1)} wins");
        }
        else ImGui.TextUnformatted(done?"Game complete":$"{BowlingPlayer(bowlingPlayer)} · Frame {card.Frame+1}");
        if(ImGui.BeginTable("##bowling-score",11,ImGuiTableFlags.Borders))
        {
            for(int row=0;row<(BowlingDuo?2:1);row++)
            {
                ImGui.TableNextRow(); ImGui.TableNextColumn(); ImGui.TextUnformatted(bowlingOpponent>=2?(row==0?"YOU":"CPU"):$"P{row+1}");
                for(int f=0;f<10;f++)
                {
                    ImGui.TableNextColumn();
                    var r=bowlingCards[row].Rolls(f);
                    var marks=string.Concat(r.Select((n,i)=>n==10?"X":i>0&&r[i-1]!=10&&r[i-1]+n==10&&(i==1||r[0]==10)?"/":n==0?"–":n.ToString()));
                    ImGui.TextUnformatted(r.Count==0?$"{f+1}":marks);
                    ImGui.TextDisabled(bowlingCards[row].TotalThrough(f)?.ToString()??" ");
                }
            }
            ImGui.EndTable();
        }
        ImGui.BeginDisabled(bowlingAnimating||done||cpu);
        ImGui.SetNextItemWidth(165*unit);
        if(ImGui.SliderFloat("Hook",ref bowlingHook,-1,1,"%+.2f")) bowlingMeter=false;
        ImGui.SameLine();
        float phase=(float)((BowlingTime-bowlingSince)/1.1%2);
        float meter=bowlingMeter?1-Math.Abs(phase-1):0;
        if(ImGui.Button(bowlingMeter?"Release":"Start power meter"))
        {
            if(bowlingMeter)
            {
                StartBowlingRoll(card,new(bowlingBoard,bowlingTarget,bowlingHook,meter));


            }
            else bowlingMeter=true;
            bowlingSince=BowlingTime;
        }
        ImGui.SameLine();
        ImGui.ProgressBar(meter,new(108*unit,0),bowlingMeter?$"{meter:P0}":"Power");
        ImGui.EndDisabled();
        ImGui.TextDisabled($"Click the approach to set release · Click near the arrows to aim{(roll is null?"":$"     Last release {roll.ReleaseMph:0.0} mph")}");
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
            return new(cx+x*half*(1-.68f*f)/.61f,origin.Y+size.Y*(.96f-.89f*f));
        }
        if(!bowlingAnimating&&!done&&!cpu&&ImGui.IsItemClicked())
        {
            var m=ImGui.GetIO().MousePos;
            if(m.Y>=At(0,.7f).Y)
                bowlingBoard=Math.Clamp((m.X-cx)*.61f/(At(.61f,0).X-cx),-.49f,.49f);
            else if(Math.Abs(m.Y-At(0,BowlingLane.Arrows).Y)<size.Y*.12f)
                bowlingTarget=Math.Clamp((m.X-cx)*.61f/(At(.61f,BowlingLane.Arrows).X-cx),-.49f,.49f);
            bowlingMeter=false;
        }
        void Strip(float left,float right,float near,float far,uint color)=>
            dl.AddQuadFilled(At(left,near),At(right,near),At(right,far),At(left,far),color);
        Strip(-.64f,.64f,-1.35f,BowlingLane.End,0xff211b18);
        for(int i=0;i<39;i++)
            Strip(-.527f+i*1.054f/39,-.527f+(i+1)*1.054f/39,-1.35f,BowlingLane.End,
                i%3==0?0xff7295c2:i%3==1?0xff7fa3ce:0xff769ac8);
        dl.AddLine(At(-.527f,0),At(.527f,0),0xff322420,2*unit);
        for(int i=-3;i<=3;i++)
        {
            float x=i*.135f,y=BowlingLane.Arrows-Math.Abs(i)*.12f;
            dl.AddTriangleFilled(At(x,y+.15f),At(x-.018f,y-.11f),At(x+.018f,y-.11f),0xff4d3d33);
        }
        if(!bowlingAnimating&&!done&&!cpu)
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
        float pinR=Math.Clamp(half*.026f,3*unit,10*unit);
        for(int i=9;i>=0;i--)
        {
            if(((pose.HasValue?bowlingBefore:card.Standing)&(1<<i))==0) continue;
            var home=BowlingLane.Pin(i);
            var p=pose is { } current&&nextPose is { } next?Vector2.Lerp(current.Pins[i],next.Pins[i],blend):home;
            var foot=At(p.X,p.Y);
            var delta=p-home;
            var tilt=Math.Clamp((delta.Length()-.025f)/.16f,0,1);
            var direction=At(p.X+delta.X,p.Y+delta.Y)-foot;
            direction=direction.LengthSquared()>.01f?Vector2.Normalize(direction):Vector2.UnitX;
            var top=foot+Vector2.Lerp(new(0,-2.05f*pinR),direction*2.1f*pinR,tilt);
            var offset=new Vector2(1.7f,2.2f)*unit;
            dl.AddLine(foot+offset,top+offset,0xff40332e,1.2f*pinR);
            dl.AddCircleFilled(foot,pinR*.68f,0xffe8e0d9);
            dl.AddLine(foot,top,0xfffff4e7,1.03f*pinR);
            var neck=Vector2.Lerp(foot,top,.68f);
            var axis=top-foot;
            var side=axis.LengthSquared()>.01f?Vector2.Normalize(new(-axis.Y,axis.X))*(pinR*.38f):Vector2.UnitX*(pinR*.38f);
            dl.AddLine(neck-side,neck+side,0xff544be6,1.6f*unit);
            dl.AddCircleFilled(top,pinR*.44f,0xfffff4e7);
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

