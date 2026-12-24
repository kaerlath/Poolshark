using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private void DrawMatchSidebars(Vector2 origin,float available,float left,float right,float height,float unit)
    {
        var next=ImGui.GetCursorScreenPos();
        DrawFixedBallGuide(origin,left-8*unit,Math.Min(height,580*unit),unit);
        ImGui.PushStyleColor(ImGuiCol.ChildBg,CircuitPanel);
        try
        {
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

    private void DrawFixedBallGuide(Vector2 start,float width,float height,float unit)
    {
        // A read-only panel doesn't need a scrollable child. Size all rows from
        // the reserved gutter, not the child viewport's scrollbar-dependent width.
        var dl=ImGui.GetWindowDrawList();
        var end=start+new Vector2(width,height);
        float pad=8*unit, line=ImGui.GetTextLineHeight();
        bool nineBall=IsMatch&&Options.RotationPool;
        float top=pad+line+10*unit, bottom=pad+(nineBall?line+4*unit:0);
        float row=Math.Max(0,Math.Min(66*unit,(height-top-bottom)/8));
        float radius=Math.Max(0,Math.Min(28*unit,Math.Min((width-2*pad)*.22f,row*.43f)));
        dl.PushClipRect(start,end,true);
        try
        {
            dl.AddRectFilled(start,end,CircuitPanel,4*unit);
            dl.AddRect(start,end,CircuitEdge,4*unit);
            dl.AddText(start+new Vector2(pad,pad),CircuitCyan,"BALL GUIDE");
            dl.AddLine(start+new Vector2(pad,top-5*unit),start+new Vector2(width-pad,top-5*unit),CircuitEdge);
            if(radius>=4*unit)
                for(int i=0;i<15;i++)
                {
                    int id=(i%2==0?1:9)+i/2;
                    var center=start+new Vector2(width*(i%2==0?.27f:.73f),top+(i/2+.5f)*row);
                    DrawGuideBall(dl,center,radius,id);
                }
            if(nineBall) dl.AddText(start+new Vector2(pad,height-pad-line),CircuitMuted,Options.Game==GameKind.TenBall?"10-ball uses 1–10":"9-ball uses 1–9");
        }
        finally { dl.PopClipRect(); }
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

    private void DrawBallGuide(float unit,int columns)
    {
        AccentText("BALL GUIDE");
        ImGui.Separator();
        var p=ImGui.GetCursorScreenPos();
        float width=ImGui.GetContentRegionAvail().X;
        float r=20*unit;
        float step=2*r+10*unit;
        var dl=ImGui.GetWindowDrawList();
        for(int i=0;i<15;i++)
        {
            int id=(i%2==0?1:9)+i/2;
            var center=p+new Vector2(width*(i%columns+.5f)/columns,(i/columns+.5f)*step);
            DrawGuideBall(dl,center,r,id);
        }
        ImGui.Dummy(new(width,((15+columns-1)/columns)*step));
        if(IsMatch&&Options.RotationPool) ImGui.TextDisabled(Options.Game==GameKind.TenBall?"10-ball uses 1–10":"9-ball uses 1–9");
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
