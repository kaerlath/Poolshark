using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private void DrawMatchSidebars(Vector2 origin,float available,float left,float right,float height,float unit)
    {
        var next=ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(origin);
        ImGui.PushStyleColor(ImGuiCol.ChildBg,CircuitPanel);
        try
        {
            if(ImGui.BeginChild("##ballGuide",new(left-8*unit,Math.Min(height,365*unit)),true)) DrawBallGuide(unit);
            ImGui.EndChild();
            if(right>0)
            {
                ImGui.SetCursorScreenPos(origin+new Vector2(available-right+8*unit,0));
                float rosterHeight=onlineMode?Math.Min(112*unit,height*.38f):0;
                if(onlineMode)
                {
                    if(ImGui.BeginChild("##watchers",new(right-8*unit,rosterHeight),true)) DrawSpectators();
                    ImGui.EndChild();
                }
                ImGui.SetCursorScreenPos(origin+new Vector2(available-right+8*unit,onlineMode?rosterHeight+8*unit:0));
                if(ImGui.BeginChild("##sidebarFeed",new(right-8*unit,Math.Max(55*unit,Math.Min(248*unit,height-(onlineMode?rosterHeight+8*unit:0)))),true))
                    DrawFeed();
                ImGui.EndChild();
            }
        }
        finally
        {
            ImGui.PopStyleColor();
            ImGui.SetCursorScreenPos(next);
        }
    }

    private void DrawCompactMatchPanels(float unit)
    {
        if(ImGui.SmallButton("Ball guide")) ImGui.OpenPopup("##compactBalls");
        if(ImGui.BeginPopup("##compactBalls"))
        {
            if(ImGui.BeginChild("##ballGuideSmall",new(100*unit,330*unit),true)) DrawBallGuide(unit);
            ImGui.EndChild(); ImGui.EndPopup();
        }
        if(onlineMode)
        {
            ImGui.SameLine();
            if(ImGui.SmallButton("Spectators")) ImGui.OpenPopup("##compactSpectators");
            if(ImGui.BeginPopup("##compactSpectators"))
            {
                if(ImGui.BeginChild("##watchersSmall",new(228*unit,150*unit),true)) DrawSpectators();
                ImGui.EndChild(); ImGui.EndPopup();
            }
        }
        if(IsMatch) { ImGui.SameLine(); DrawMatchFeed(); }
    }

    private void DrawBallGuide(float unit)
    {
        AccentText("BALL GUIDE");
        ImGui.Separator();
        var p=ImGui.GetCursorScreenPos();
        float step=31*unit,r=11*unit;
        float width=ImGui.GetContentRegionAvail().X;
        var dl=ImGui.GetWindowDrawList();
        for(int i=0;i<8;i++)
        {
            DrawBall(dl,p+new Vector2(width*.27f,(i+.5f)*step),r,new Ball(i+1,default));
            if(i<7) DrawBall(dl,p+new Vector2(width*.73f,(i+.5f)*step),r,new Ball(i+9,default));
        }
        ImGui.Dummy(new(width,8*step));
        if(IsMatch&&Options.Game==GameKind.NineBall) ImGui.TextDisabled("9-ball uses 1–9");
    }

    private void DrawSpectators()
    {
        var watchers=frame?.Guests?.Where(g=>g.Seat<0&&g.Connected).OrderBy(g=>g.Name,StringComparer.OrdinalIgnoreCase).ToArray()??[];
        AccentText($"SPECTATORS · {watchers.Length}");
        ImGui.Separator();
        if(watchers.Length==0) ImGui.TextDisabled("No spectators connected");
        foreach(var watcher in watchers) ImGui.TextWrapped(watcher.Name);
    }

    private void DrawFeed()
    {
        var events=onlineMode?frame?.Feed??[]:localFeed.ToArray();
        AccentText("MATCH FEED");
        ImGui.Separator();
        if(events.Length==0) ImGui.TextDisabled("No recorded events yet.");
        bool follow=ImGui.GetScrollY()>=ImGui.GetScrollMaxY()-2;
        for(int i=0;i<events.Length;i++)
        {
            ImGui.TextWrapped($"R{events[i].Rack}  ·  {events[i].Text}");
            if(i+1<events.Length) ImGui.Separator();
        }
        if(follow&&events.Length>0) ImGui.SetScrollHereY(1);
    }
}
