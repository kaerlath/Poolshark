using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;
namespace Poolshark;
internal sealed partial class TableWindow
{
    private void DrawPhantomGame(BoardGameView state,PhantomView view,int viewer,bool canAct,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        float width=Math.Min(ImGui.GetContentRegionAvail().X,900*unit),height=width*.75f;
        var p=ImGui.GetCursorScreenPos();var d=ImGui.GetWindowDrawList();
        ImGui.InvisibleButton("##phantom-map",new Vector2(width,height));
        Vector2 At(int n)=>p+new Vector2(BoardGame.PhantomNodes[n].X*width,BoardGame.PhantomNodes[n].Y*height);
        d.AddRectFilled(p,p+new Vector2(width,height),0xff26333b,8*unit);
        for(int i=0;i<12;i++)
        {
            var a=p+new Vector2((i%4)*width/4,(i/4)*height/3);
            d.AddRectFilled(a+new Vector2(3),a+new Vector2(width/4-3,height/3-3),i%2==0?0xff3f4947:0xff35413f,10*unit);
        }
        foreach(var e in BoardGame.PhantomEdges.OrderByDescending(e=>e.Transport))
            d.AddLine(At(e.A),At(e.B),TravelColors[e.Transport],(e.Transport==0?1.4f:3.2f)*unit);
        float radius=Math.Max(8*unit,width/83);
        var mouse=ImGui.GetIO().MousePos;
        for(int n=0;n<BoardGame.PhantomNodes.Length;n++)
        {
            var c=At(n);bool legal=canAct&&view.Legal.Any(m=>m.Position==n&&m.Transport==phantomTransport);
            d.AddCircleFilled(c,radius,legal?0xff356e91:0xff263039);
            d.AddCircle(c,radius,n==phantomTarget?0xff7effff:legal?0xffa6f2ff:0xff8b9ca5,24,legal?2:1);
            PokerLabel(d,(n+1).ToString(),c,radius*1.05f,0xfff1e8d6);
            if(legal&&ImGui.IsItemHovered()&&Vector2.Distance(mouse,c)<radius&&ImGui.IsMouseClicked(ImGuiMouseButton.Left))phantomTarget=n;
        }
        for(int s=0;s<view.Locations.Length;s++)
        {
            if(view.Locations[s]<0||state.Conceded[s])continue;
            var c=At(view.Locations[s])+new Vector2(0,-radius*1.1f);
            d.AddCircleFilled(c,radius*.75f,ClassicPlayerColors[s]);
            PokerLabel(d,s==view.PhantomSeat?"P":(s+1).ToString(),c,radius,0xff17242c);
        }
        ImGui.TextWrapped($"Move {view.Moves}/24  ·  Last sighting: {(view.LastSighting<0?"Unknown":(view.LastSighting+1).ToString())}");
        for(int s=0;s<state.SeatCount;s++)
        {
            if(s>0)ImGui.SameLine();
            ImGui.TextColored(ImGui.ColorConvertU32ToFloat4(ClassicPlayerColors[s]),$"{player(s)} · {(s==view.PhantomSeat?"Phantom":"Investigator")}");
        }
        if(viewer>=0)
        {
            ImGui.BeginDisabled(!canAct);
            for(int t=0;t<(viewer==view.PhantomSeat?4:3);t++)
            {
                if(t>0)ImGui.SameLine();
                if(ImGui.RadioButton($"{BoardGame.PhantomTransport[t]} ({view.Tickets[viewer][t]})",phantomTransport==t)){phantomTransport=t;phantomTarget=-1;}
            }
            ImGui.BeginDisabled(!view.Legal.Any(m=>m.Position==phantomTarget&&m.Transport==phantomTransport));
            if(CyanButton(phantomTarget<0?"Select destination":$"Travel to {phantomTarget+1}"))act(new("phantom-move",phantomTarget,Color:phantomTransport));
            ImGui.EndDisabled();
            if(viewer==view.PhantomSeat&&view.DoubleRemaining==0&&view.DoubleTickets>0){ImGui.SameLine();if(ImGui.Button($"Double move ({view.DoubleTickets})"))act(new("phantom-double"));}
            ImGui.EndDisabled();
        }
        ImGui.TextWrapped(string.Join("  ·  ",view.Trail.TakeLast(12).Select(x=>$"{x.Move}: {BoardGame.PhantomTransport[x.Transport]}{(x.Sighting is int n?$" ({n+1})":"")}")));
    }
    private void DrawWyrmGame(BoardGameView state,WyrmView view,int viewer,bool canAct,long now,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        var budget=ClassicLayoutBudget(unit);
        float padding=ImGui.GetStyle().CellPadding.X;
        bool wide=budget.X>=760*unit;
        float panelWidth=Math.Clamp(budget.X*.28f,260*unit,460*unit);
        float boardWidth=wide?budget.X-panelWidth-4*padding:budget.X;
        float size=Math.Max(1,MathF.Floor(Math.Min(boardWidth,budget.Y-4*unit)));
        long elapsed=now-wyrmAnimationAt;
        bool rolling=view.RollNumber>0&&elapsed<WyrmDiceDuration;
        bool animating=view.RollNumber>0&&now<wyrmAnimationEnds;
        var positions=view.Positions.ToArray();
        if(animating&&view.Rider>=0&&view.Rider<positions.Length)
        {
            int step=rolling?0:(int)Math.Max(0,(elapsed-WyrmDiceDuration)/150);
            positions[view.Rider]=Math.Min(view.Landing,view.Start+step);
        }
        if(wide&&ImGui.BeginTable("##wyrm-layout",2,ImGuiTableFlags.SizingFixedFit,new Vector2(budget.X,0)))
        {
            ImGui.TableSetupColumn("Board",ImGuiTableColumnFlags.WidthFixed,size);
            ImGui.TableSetupColumn("Players and dice",ImGuiTableColumnFlags.WidthStretch,1);
            ImGui.TableNextColumn();DrawWyrmBoard(state,view,positions,size,unit);
            ImGui.TableNextColumn();DrawWyrmControls(state,view,positions,viewer,canAct,rolling,elapsed,unit,ImGui.GetContentRegionAvail().X,player,act);
            ImGui.EndTable();
        }
        else
        {
            DrawWyrmBoard(state,view,positions,size,unit);
            DrawWyrmControls(state,view,positions,viewer,canAct,rolling,elapsed,unit,budget.X,player,act);
        }
    }
    private void DrawWyrmBoard(BoardGameView state,WyrmView view,int[] positions,float size,float unit)
    {
        var p=ImGui.GetCursorScreenPos();var d=ImGui.GetWindowDrawList();float cell=size/10;
        Vector2 At(int n){int i=Math.Clamp(n,1,100)-1,row=i/10,col=i%10;return p+new Vector2((row%2==0?col:9-col)+.5f,9-row+.5f)*cell;}
        ImGui.InvisibleButton("##wyrm-map",new Vector2(size));
        d.AddRectFilled(p,p+new Vector2(size),0xff263630,6*unit);
        if(ClassicArt("wyrms-map") is {} map)d.AddImage(map.Handle,p,p+new Vector2(size),Vector2.Zero,Vector2.One,0xffb5b5b5);
        for(int n=1;n<=100;n++)
        {
            var c=At(n);var a=c-new Vector2(cell*.48f);var b=c+new Vector2(cell*.48f);
            d.AddRectFilled(a,b,n%2==0?0x7535473fu:0x754d4033u,3*unit);
            d.AddRect(a,b,0x956cc3aa,3*unit);
            var label=c+new Vector2(-cell*.25f,-cell*.31f);
            d.AddRectFilled(label-new Vector2(cell*.21f,cell*.13f),label+new Vector2(cell*.21f,cell*.13f),0xc5222929,3*unit);
            PokerLabel(d,n.ToString(),label,cell*.25f,0xfff5edcc);
        }
        foreach(var pair in BoardGame.Waygates.Concat(BoardGame.WyrmSlides))
        {
            var a=At(pair.Key);var b=At(pair.Value);bool gate=pair.Value>pair.Key;
            uint color=gate?0xffe4c58e:0xff7377ee;
            d.AddLine(a,b,0xb0102532,5*unit);d.AddLine(a,b,color,2*unit);
            if(ClassicArt(gate?"waygate":"wyrm") is {} icon)d.AddImage(icon.Handle,a-new Vector2(cell*.34f),a+new Vector2(cell*.34f));
        }
        foreach(var group in Enumerable.Range(0,state.SeatCount).Where(s=>!state.Conceded[s]).GroupBy(s=>Math.Max(1,positions[s])))
        {
            var occupants=group.ToArray();
            int columns=occupants.Length<=2?occupants.Length:occupants.Length<=4?2:3;
            int rows=(occupants.Length+columns-1)/columns;
            float tokenSize=cell*Math.Min(.78f/columns,.78f/rows);
            for(int i=0;i<occupants.Length;i++)
            {
                int s=occupants[i];
                var c=At(group.Key)+new Vector2((i%columns-(columns-1)/2f)*tokenSize,(i/columns-(rows-1)/2f)*tokenSize+cell*.08f);
                var half=new Vector2(tokenSize*.5f);
                d.AddCircleFilled(c+new Vector2(0,tokenSize*.25f),tokenSize*.42f,ClassicPlayerColors[s]);
                DrawFig(d,view.Tokens[s],c-half,c+half);
                var badge=c+new Vector2(tokenSize*.32f,tokenSize*.32f);
                d.AddCircleFilled(badge,tokenSize*.19f,0xff17242c);
                PokerLabel(d,(s+1).ToString(),badge,tokenSize*.30f,0xffffffff);
            }
        }
    }
    private void DrawWyrmControls(BoardGameView state,WyrmView view,int[] positions,int viewer,bool canAct,bool rolling,long elapsed,float unit,float width,Func<int,string> player,Action<BoardMove> act)
    {
        AccentText("ADVENTURERS");
        var d=ImGui.GetWindowDrawList();
        for(int s=0;s<state.SeatCount;s++)
        {
            float rowHeight=48*unit;
            var p=ImGui.GetCursorScreenPos();
            ImGui.Dummy(new Vector2(width,rowHeight));
            d.AddRectFilled(p,p+new Vector2(width,rowHeight),s==state.Turn&&!state.Finished?0xff344c4c:0xff2b3434,5*unit);
            d.AddRectFilled(p,p+new Vector2(4*unit,rowHeight),ClassicPlayerColors[s],3*unit);
            DrawFig(d,view.Tokens[s],p+new Vector2(7*unit,2*unit),p+new Vector2(49*unit,44*unit));
            d.PushClipRect(p+new Vector2(53*unit,0),p+new Vector2(width,rowHeight),true);
            d.AddText(p+new Vector2(54*unit,5*unit),ClassicPlayerColors[s],$"{s+1} · {player(s)}");
            d.AddText(p+new Vector2(54*unit,25*unit),0xffe0e6e3,state.Conceded[s]?"Conceded":positions[s]==0?"At the start":$"Space {positions[s]} / 100");
            d.PopClipRect();
        }
        if(viewer>=0)
        {
            ImGui.Spacing();AccentText("YOUR FIGURINE");
            bool locked=view.HasRolled[viewer];
            ImGui.TextWrapped(locked?"Figurine locked for this game.":"Choose your adventurer before your first roll.");
            float gap=ImGui.GetStyle().ItemSpacing.X;
            int columns=Math.Clamp((int)((width+gap)/(67*unit+gap)),1,6);
            float tokenSize=Math.Max(1,Math.Min(82*unit,(width-(columns-1)*gap)/columns));
            ImGui.BeginDisabled(!canAct||locked);
            for(int i=0;i<12;i++)
            {
                if(i%columns!=0)ImGui.SameLine();
                ImGui.PushID(i);
                var a=ImGui.GetCursorScreenPos();
                if(ImGui.InvisibleButton("##token",new Vector2(tokenSize)))act(new("wyrm-token",i));
                d.AddRectFilled(a,a+new Vector2(tokenSize),view.Tokens[viewer]==i?0xff766348:0xff34363a,4*unit);
                DrawFig(d,i,a,a+new Vector2(tokenSize));
                if(view.Tokens[viewer]==i)d.AddRect(a,a+new Vector2(tokenSize),0xffa5e6ff,4*unit,ImDrawFlags.None,2*unit);
                if(ImGui.IsItemHovered())ImGui.SetTooltip(FigureLabels[i%6]);
                ImGui.PopID();
            }
            ImGui.EndDisabled();
        }
        ImGui.Spacing();AccentText("DICE TRAY");
        float trayW=Math.Max(1,Math.Min(width,500*unit)),trayH=160*unit;var tray=ImGui.GetCursorScreenPos();
        var felt=TrayFelts[Math.Clamp(settings.FiveDiceFelt,0,TrayFelts.Length-1)];
        var skin=TraySkins[Math.Clamp(settings.FiveDiceSkin,0,TraySkins.Length-1)];
        var texture=skin.File is {} file?textures.GetFromFile(Path.Combine(assetDirectory,"DiceSkins",file+".png")).GetWrapOrDefault():null;
        d.AddRectFilled(tray,tray+new Vector2(trayW,trayH),felt.Felt,8*unit);d.AddRect(tray,tray+new Vector2(trayW,trayH),felt.Rim,8*unit);
        float progress=rolling?wyrmMotion.Progress(elapsed):1;
        var offset=rolling?wyrmMotion.Offset(progress,new Vector2(trayW*.7f,trayH)):Vector2.Zero;
        var rotation=rolling?wyrmMotion.Rotation(progress,Quaternion.Identity):Quaternion.Identity;
        d.PushClipRect(tray,tray+new Vector2(trayW,trayH),true);
        if(view.Roll>0)DrawTrayDie(d,tray+new Vector2(trayW/2,trayH/2)+offset,Math.Min(95*unit,trayW*.48f),view.Roll,rotation,false,skin,texture);
        else PokerLabel(d,"Ready to roll",tray+new Vector2(trayW/2,trayH/2),18*unit,0xfff5edcc);
        d.PopClipRect();ImGui.Dummy(new Vector2(trayW,trayH));
        ImGui.BeginDisabled(!canAct);
        if(CyanButton("Roll die"))act(new("wyrm-roll"));
        ImGui.EndDisabled();
        ImGui.TextWrapped("Reach space 100 exactly. Waygates carry you forward; wyrms send you backward.");
    }
}

