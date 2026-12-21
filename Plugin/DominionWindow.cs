using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private static readonly uint[] DominionColors=[0xff6975ef,0xfff3b46a,0xff7bd887,0xff68c8f2];
    private (string Game,long Revision,int Turn) dominionDraftKey;
    private int dominionFrom=-1,dominionTo=-1,dominionEdge=-1;

    private void DrawDominion(BoardGameView state,int viewer,bool waiting,bool canAct,float unit,string game,
        Func<int,string> player,Action<BoardMove> act,bool onlineGame)
    {
        if(state.Dominion is not {} view)return;
        var key=(game,state.ActionRevision,state.Turn);
        if(dominionDraftKey!=key)
        {
            dominionDraftKey=key;dominionFrom=dominionTo=dominionEdge=-1;
        }
        DisplayHeading(BoardGame.DominionTitle);
        AccentText(state.Finished?BoardResultHeading(state,state.CompletedViewer??viewer,player):
            waiting?"Waiting for players":state.Turn==viewer?"Your turn":$"{player(state.Turn)} to play");
        if(ImGui.BeginChild("##dominion-layout",Vector2.Zero,false))
        {
            var budget=ClassicLayoutBudget(unit);
            bool wide=budget.X>=650*unit;
            float gap=16*unit,panelWidth=Math.Clamp(budget.X*.27f,245*unit,355*unit);
            float maxWidth=wide?budget.X-panelWidth-gap:budget.X;
            float size=Math.Max(210*unit,Math.Min(maxWidth,Math.Max(210*unit,budget.Y-24*unit)));
            DrawDominionBoard(state,view,canAct,unit,size);
            if(wide)ImGui.SameLine(0,gap);
            if(ImGui.BeginChild("##dominion-controls",new(wide?panelWidth:0,wide?size:0),true))
                DrawDominionControls(state,view,viewer,waiting,canAct,unit,player,act,onlineGame);
            ImGui.EndChild();
        }
        ImGui.EndChild();
    }

    private void DrawDominionBoard(BoardGameView state,DominionView view,bool canAct,float unit,float size)
    {
        var draw=ImGui.GetWindowDrawList();
        var origin=ImGui.GetCursorScreenPos();
        float border=size*.08f,cell=(size-2*border)/7;
        Vector2 start=origin+new Vector2(border),end=start+new Vector2(7*cell);
        Vector2 CellOrigin(int id)=>start+new Vector2(id%7,id/7)*cell;
        Vector2 Center(int id)=>CellOrigin(id)+new Vector2(cell*.5f);
        Vector2 EdgeCenter(int edge){var (a,b)=BoardGame.DominionEdge(edge);return (Center(a)+Center(b))*.5f;}
        var next=view.Legal.Where(a=>a.From==dominionFrom).ToArray();
        var edges=next.Where(a=>a.To==dominionTo).ToArray();
        var backdrop=ClassicArt("dominion-board");
        if(backdrop is not null)draw.AddImage(backdrop.Handle,origin,origin+new Vector2(size));
        else draw.AddRectFilled(origin,origin+new Vector2(size),0xff222230,9*unit);
        draw.AddRect(origin,origin+new Vector2(size),Gold,9*unit,ImDrawFlags.None,2*unit);
        draw.AddRect(start-new Vector2(3*unit),end+new Vector2(3*unit),0xff846951,3*unit);
        for(int id=0;id<49;id++)
        {
            var p=CellOrigin(id);
            uint tile=(id/7+id%7)%2==0?0xff43434a:0xff393a40;
            if(backdrop is not null)tile=(tile&0xffffff)|0x50000000;
            draw.AddRectFilled(p+new Vector2(1*unit),p+new Vector2(cell-1*unit),tile,2*unit);
            draw.AddRectFilledMultiColor(p,p+new Vector2(cell),0x173be0ee,0x081c1c24,0x3809090d,0x160b0b18);
            int owner=view.Territory[id];
            if(owner>=0)draw.AddRectFilled(p+new Vector2(2*unit),p+new Vector2(cell-2*unit),(DominionColors[owner]&0xffffff)|0x54000000,2*unit);
            draw.AddRect(p+new Vector2(2*unit),p+new Vector2(cell-2*unit),0xff68626a,3*unit);
            if(canAct&&((view.Placing&&view.Pieces[id]<0)||(!view.Placing&&next.Any(a=>a.To==id))))
                draw.AddRect(p+new Vector2(5*unit),p+new Vector2(cell-5*unit),CircuitCyan,4*unit,ImDrawFlags.None,2*unit);
            if(id==dominionFrom||id==dominionTo)
                draw.AddRect(p+new Vector2(3*unit),p+new Vector2(cell-3*unit),Gold,4*unit,ImDrawFlags.None,3*unit);
            draw.AddText(p+new Vector2(4*unit,4*unit),0xffbab8b4,$"{(char)('A'+id%7)}{id/7+1}");
        }
        void Wall(int edge,uint color,bool ghost)
        {
            var (a,b)=BoardGame.DominionEdge(edge);var mid=EdgeCenter(edge);
            var half=a/7==b/7?new Vector2(0,cell*.46f):new Vector2(cell*.46f,0);
            float width=Math.Max(4*unit,cell*.105f);
            draw.AddLine(mid-half,mid+half,0xff1c191c,width+4*unit);
            draw.AddLine(mid-half,mid+half,color,width);
            if(!ghost)draw.AddLine(mid-half,mid+half,0x66ffffff,Math.Max(1*unit,width*.30f));
            foreach(var gem in new[]{mid-half,mid+half})
            {
                float r=Math.Max(3*unit,width*.75f);
                draw.AddQuadFilled(gem-new Vector2(r,0),gem-new Vector2(0,r),gem+new Vector2(r,0),gem+new Vector2(0,r),color);
                draw.AddLine(gem-new Vector2(0,r),gem+new Vector2(r,0),0x99ffffff,unit);
            }
        }
        for(int edge=0;edge<84;edge++)if(view.Walls[edge]>=0)Wall(edge,DominionColors[view.Walls[edge]],false);
        if(canAct&&dominionTo>=0&&!view.Placing)
        {
            foreach(var edge in edges)
                Wall(edge.Edge,edge.Edge==dominionEdge?Gold:edge.Break?0xb0aeb2ff:0xa0d4efad,true);
        }
        for(int id=0;id<49;id++)
        {
            int seat=view.Pieces[id];
            if(id==dominionFrom&&dominionTo>=0&&dominionFrom!=dominionTo)seat=-1;
            if(id==dominionTo&&canAct)seat=state.Turn;
            if(seat<0)continue;
            var c=Center(id);
            draw.AddCircleFilled(c+new Vector2(0,cell*.19f),cell*.32f,0xff1a1820,32);
            draw.AddCircleFilled(c+new Vector2(0,cell*.16f),cell*.29f,DominionColors[seat],32);
            var half=new Vector2(cell*.39f);
            DrawFig(draw,(seat%2)*6+seat/2,c-half,c+half);
        }
        ImGui.InvisibleButton("##dominion-board",new Vector2(size));
        if(!canAct||!ImGui.IsItemClicked())return;
        var mouse=ImGui.GetIO().MousePos;
        if(!view.Placing&&dominionTo>=0)
        {
            var nearest=edges.OrderBy(a=>Vector2.DistanceSquared(mouse,EdgeCenter(a.Edge))).FirstOrDefault();
            if(nearest is not null&&Vector2.Distance(mouse,EdgeCenter(nearest.Edge))<cell*.24f)
            {dominionEdge=nearest.Edge;return;}
        }
        var relative=(mouse-start)/cell;
        if(relative.X<0||relative.Y<0||relative.X>=7||relative.Y>=7)return;
        int clicked=(int)relative.X+(int)relative.Y*7;
        if(view.Placing)
        {
            if(view.Pieces[clicked]<0)dominionTo=clicked;
            return;
        }
        if(dominionFrom>=0&&next.Any(a=>a.To==clicked))
        {dominionTo=clicked;dominionEdge=-1;return;}
        if(view.Pieces[clicked]==state.Turn&&view.Legal.Any(a=>a.From==clicked))
        {dominionFrom=clicked;dominionTo=dominionEdge=-1;}
    }

    private void DrawDominionControls(BoardGameView state,DominionView view,int viewer,bool waiting,bool canAct,float unit,
        Func<int,string> player,Action<BoardMove> act,bool onlineGame)
    {
        int seconds=(int)Math.Ceiling(Math.Max(0,(view.ActionMs??0)-(onlineGame?Math.Max(0,Environment.TickCount64-view.ReceivedAt):0))/1000d);
        DrawTableClock("TURN TIMER",waiting||state.Finished?null:seconds,!waiting&&!state.Finished,view.Placing?"Place pieces":"Move and build",ImGui.GetContentRegionAvail().X,unit);
        ImGui.Spacing();
        AccentText("TERRITORY");
        for(int seat=0;seat<state.SeatCount;seat++)
        {
            ImGui.TextColored(DominionColors[seat],player(seat));
            if(seat==state.Turn&&!state.Finished){ImGui.SameLine();ImGui.TextDisabled("TURN");}
            ImGui.TextWrapped(state.Conceded[seat]?"Conceded":view.Placing?$"{view.Remaining[seat]} pieces to place":
                $"{state.Totals[seat]} tiles · Largest region {view.Largest[seat]}"+(state.SeatCount>2?$" · Breaks {view.Breaks[seat]}":""));
            ImGui.ProgressBar(state.Totals[seat]/49f,new Vector2(-1,8*unit),"");
            ImGui.Separator();
        }
        AccentText("YOUR MOVE");
        string instruction=view.Placing?"Select an empty tile to place your piece.":
            dominionFrom<0?"Select one of your pieces.":dominionTo<0?"Choose a highlighted destination. Select the same tile to stay.":
            dominionEdge<0?"Select an edge beside the piece to build or break a wall.":"Review your changes and confirm.";
        ImGui.TextWrapped(state.Finished?state.Message:waiting?"Waiting for all players to connect.":canAct?instruction:$"{player(state.Turn)} is playing.");
        DominionAction? action=view.Legal.FirstOrDefault(a=>view.Placing?a.To==dominionTo:a.From==dominionFrom&&a.To==dominionTo&&a.Edge==dominionEdge);
        ImGui.BeginDisabled(!canAct||action is null);
        if(CyanButton(view.Placing?"Place piece":action?.Break==true?"Break wall":"Confirm turn",new(-1,35*unit))&&action is not null)
            act(view.Placing?new("dominion-place",action.To):new("dominion-turn",action.Break?1:0,Choices:[action.From,action.To,action.Edge]));
        ImGui.EndDisabled();
        ImGui.BeginDisabled(!canAct);
        if(ImGui.Button("Clear selection",new(-1,30*unit)))dominionFrom=dominionTo=dominionEdge=-1;
        ImGui.EndDisabled();
        ImGui.Spacing();
        ImGui.TextDisabled("One point per claimed square.");
        ImGui.TextWrapped("Territory contains pieces of only one player. Empty or contested regions are neutral. Largest region breaks a tied score.");
    }
}
