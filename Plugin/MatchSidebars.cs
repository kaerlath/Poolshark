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
            if(ImGui.BeginChild("##ballGuide",new(left-8*unit,Math.Min(height,580*unit)),true)) DrawBallGuide(unit,2,height);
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
            if(ImGui.BeginChild("##ballGuideSmall",new(245*unit,255*unit),true)) DrawBallGuide(unit,4);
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

    private void DrawBallGuide(float unit,int columns=2,float availableHeight=255)
    {
        AccentText("BALL GUIDE");
        ImGui.Separator();
        var p=ImGui.GetCursorScreenPos();
        float width=ImGui.GetContentRegionAvail().X;
        float r=columns==2?Math.Clamp(Math.Min(width*.185f,(availableHeight-118*unit)/16),20*unit,28*unit):20*unit;
        float step=2*r+10*unit;
        var dl=ImGui.GetWindowDrawList();
        for(int i=0;i<15;i++)
        {
            int id=(i%2==0?1:9)+i/2;
            var center=p+new Vector2(width*(i%columns+.5f)/columns,(i/columns+.5f)*step);
            DrawGuideBall(dl,center,r,id);
        }
        ImGui.Dummy(new(width,((15+columns-1)/columns)*step));
        if(IsMatch&&Options.Game==GameKind.NineBall) ImGui.TextDisabled("9-ball uses 1–9");
    }

    private static void DrawGuideBall(ImDrawListPtr dl,Vector2 center,float radius,int id)
    {
        uint color=Colors[id>8?id-8:id];
        dl.AddCircleFilled(center+new Vector2(1,2),radius,0x900d1015,32);
        dl.AddCircleFilled(center,radius,id>8?Ivory:color,32);
        if(id>8)
        {
            // Flat, front-facing stripe for the reference panel.
            for(int row=-5;row<5;row++)
            {
                float top=row*.10f,bottom=(row+1)*.10f;
                float width=radius*MathF.Sqrt(1-MathF.Max(top*top,bottom*bottom));
                dl.AddRectFilled(center+new Vector2(-width,top*radius),center+new Vector2(width,bottom*radius),color);
            }
        }
        dl.AddCircle(center,radius,0xff896f60,32);
        dl.AddCircleFilled(center,radius*.63f,0xfffcf9f2,28);
        string text=id.ToString();
        float fontSize=radius*.90f;
        var measured=ImGui.CalcTextSize(text)*(fontSize/ImGui.GetFontSize());
        dl.AddText(ImGui.GetFont(),fontSize,center-measured*.5f,0xff171a20,text);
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
