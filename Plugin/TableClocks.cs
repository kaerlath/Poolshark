using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;
internal sealed partial class TableWindow
{
    private static float ClockStripHeight(float unit)=>39*unit+ImGui.GetStyle().ItemSpacing.Y;

    private ShotClockFrame? CurrentShotClock()
    {
        if(!IsMatch||Options.ShotClockSeconds==0)return null;
        return onlineMode?frame?.Clock:new((int)Math.Ceiling(match.TimeLeft),match.Timeouts(0),match.Timeouts(1),
            match.LastTimedOutSeat,localStarted&&!game.Active&&!match.Aborted&&match.State.Phase!=EightBallPhase.Finished);
    }

    private void DrawShotClock(ShotClockFrame clock,float width,float unit)
    {
        bool connected=!onlineMode||online.Connected;
        bool running=connected&&clock.Running;
        var status=!connected?"Disconnected":running?"":RulesState.Phase==EightBallPhase.Finished?"Rack ended":
            game.Active?"Paused while balls roll":"Waiting for turn";
        string side=Options.Game==GameKind.Cutthroat?"Timeout passes the turn":Options.Game==GameKind.LastCueStanding?
            "Timeout costs one life":$"Timeouts  {clock.PlayerOneTimeouts}/3 · {clock.PlayerTwoTimeouts}/3";
        if(running&&clock.LastTimedOutSeat is int seat)side+=$"  |  P{seat+1} timed out";
        DrawTableClock("SHOT TIMER",connected?clock.SecondsLeft:null,running,status.Length>0?status:side,width,unit);
    }

    private static int? PokerPlaySeconds(PokerView view,bool connected,long now)
        =>connected&&view.Actor>=0&&view.ActionMs is int remaining
            ?(int)Math.Ceiling(Math.Max(0,remaining-(now-view.ReceivedAt))/1000d):null;

    private void DrawPokerPlayClock(PokerView view,int? seconds,float unit)
    {
        bool active=seconds.HasValue;

        string status=!online.Connected?"Disconnected":view.Actor<0?"Between hands":
            view.ActionMs is null?"Relay timer unavailable":$"{view.Seats.ElementAtOrDefault(view.Actor)?.Name??"Player"} to act";
        DrawTableClock("PLAY TIMER",seconds,active,status,ImGui.GetContentRegionAvail().X,unit);
    }

    private static void DrawTableClock(string label,int? seconds,bool running,string status,float width,float unit)
    {
        var origin=ImGui.GetCursorScreenPos();
        float w=Math.Min(width,145*unit),h=39*unit;
        if(w<=0)return;
        var a=origin+new Vector2(width-w,0);
        var b=a+new Vector2(w,h);
        var dl=ImGui.GetWindowDrawList();
        uint ink=!running?0xffbfb7ac:seconds<=5?0xff8499ff:seconds<=10?Gold:CircuitCyan;
        dl.AddRectFilled(a,b,0xff2e241c,6*unit);
        dl.AddRect(a,b,ink,6*unit);
        float font=ImGui.GetFontSize();
        var display=seconds is int count?$"{Math.Max(0,count)/60}:{Math.Max(0,count)%60:00}":"--:--";
        float fs=font*1.36f;
        var valueWidth=ImGui.CalcTextSize(display).X*fs/font;
        dl.AddText(ImGui.GetFont(),font*.72f,a+new Vector2(8,4)*unit,0xffddd5c9,label);
        dl.AddText(ImGui.GetFont(),fs,new(b.X-valueWidth-8*unit,a.Y+13*unit),ink,display);
        if(width>w+28*unit)
        {
            dl.PushClipRect(origin,a+new Vector2(-8*unit,h),true);
            dl.AddText(origin+new Vector2(0,12*unit),0xffd7cab9,status);
            dl.PopClipRect();
        }
        ImGui.Dummy(new(width,h));
    }
}
