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
        var positions=view.Positions.ToArray();
        var bravery=view.Adventure?.Bravery.ToArray()??new bool[state.SeatCount];
        var motions=new WyrmMovement?[state.SeatCount];var motionTimes=new long[state.SeatCount];
        void ShowMotion(WyrmMovement movement,long time)
        {
            if(time>=WyrmMotionDuration(movement))return;
            motions[movement.Seat]=movement;motionTimes[movement.Seat]=time;
            float progress=WyrmWalkDuration(movement)==0?1:Math.Clamp(time/(float)WyrmWalkDuration(movement),0,1);
            positions[movement.Seat]=(int)MathF.Round(movement.Start+(movement.Landing-movement.Start)*progress);
            if(movement.BraverySpent)bravery[movement.Seat]=true;
        }
        if(view.Adventure is {} adventure&&adventure.CardRollNumber==view.RollNumber)
        {
            foreach(var movement in adventure.Movements)ShowMotion(movement,now-wyrmCardAnimationAt);
            if(adventure.ProtectionGained&&now<wyrmBaseAnimationEnds)bravery[adventure.Drawer]=false;
        }
        if(view.Rider>=0&&now<wyrmBaseAnimationEnds)ShowMotion(new(view.Rider,view.Start,view.Landing,view.End,view.BraverySpent),elapsed-WyrmDiceDuration);
        if(wide&&ImGui.BeginTable("##wyrm-layout",2,ImGuiTableFlags.SizingFixedFit,new Vector2(budget.X,0)))
        {
            ImGui.TableSetupColumn("Board",ImGuiTableColumnFlags.WidthFixed,size);
            ImGui.TableSetupColumn("Players and dice",ImGuiTableColumnFlags.WidthStretch,1);
            ImGui.TableNextColumn();DrawWyrmBoard(state,view,positions,bravery,motions,motionTimes,size,unit);
            ImGui.TableNextColumn();DrawWyrmControls(state,view,positions,bravery,viewer,canAct,rolling,elapsed,unit,ImGui.GetContentRegionAvail().X,player,act);
            ImGui.EndTable();
        }
        else
        {
            DrawWyrmBoard(state,view,positions,bravery,motions,motionTimes,size,unit);
            DrawWyrmControls(state,view,positions,bravery,viewer,canAct,rolling,elapsed,unit,budget.X,player,act);
        }
    }
    private static int WyrmWalkDuration(WyrmMovement movement)=>Math.Min(1800,Math.Abs(movement.Landing-movement.Start)*150);
    private static int WyrmMotionDuration(WyrmMovement movement)=>WyrmWalkDuration(movement)+(movement.Landing!=movement.End?650:0);
    private static Vector2 WyrmSlidePoint(Vector2 a,Vector2 b,float cell,int start,float t)
    {
        var delta=b-a;var normal=Vector2.Normalize(new Vector2(-delta.Y,delta.X));
        float curve=Math.Min(cell*.7f,delta.Length()*.25f)*(start%2==0?1:-1);
        var c=a+delta*.25f+normal*curve;var d=a+delta*.7f-normal*curve*.66f;
        float k=1-t;return k*k*k*a+3*k*k*t*c+3*k*t*t*d+t*t*t*b;
    }
    private void DrawWyrmBoard(BoardGameView state,WyrmView view,int[] positions,bool[] bravery,WyrmMovement?[] motions,long[] motionTimes,float size,float unit)
    {
        var p=ImGui.GetCursorScreenPos();var d=ImGui.GetWindowDrawList();float cell=size/10;
        Vector2 At(int n){int i=Math.Clamp(n,1,100)-1,row=i/10,col=i%10;return p+new Vector2((row%2==0?col:9-col)+.5f,9-row+.5f)*cell;}
        ImGui.InvisibleButton("##wyrm-map",new Vector2(size));
        d.AddRectFilled(p,p+new Vector2(size),0xff263630,6*unit);
        if(ClassicArt("wyrms-map") is {} map)d.AddImage(map.Handle,p,p+new Vector2(size),Vector2.Zero,Vector2.One,0xffeeeeee);
        for(int n=1;n<=100;n++)
        {
            var c=At(n);var a=c-new Vector2(cell*.48f);var b=c+new Vector2(cell*.48f);
            d.AddRectFilled(a,b,n%2==0?0x3535473fu:0x354d4033u,3*unit);
            d.AddRect(a,b,0x956cc3aa,3*unit);
        }
        void Badge(string text,Vector2 center,uint tint,float font)
        {
            float w=ImGui.CalcTextSize(text).X*font/ImGui.GetFontSize()+cell*.09f;
            var half=new Vector2(w*.5f,font*.67f);
            d.AddRectFilled(center-half,center+half,0xf022292b,3*unit);
            d.AddRect(center-half,center+half,tint,3*unit);
            PokerLabel(d,text,center,font,tint);
        }
        foreach(var pair in BoardGame.WyrmSlides)
        {
            var a=At(pair.Key);var b=At(pair.Value);
            for(int layer=0;layer<3;layer++)
            {
                uint color=layer==0?0xe9231818u:layer==1?0xff554b8eu:0xff83b3e4u;
                float thickness=cell*(layer==0?.21f:layer==1?.17f:.105f);
                var prior=a;
                for(int i=1;i<=36;i++){var next=WyrmSlidePoint(a,b,cell,pair.Key,i/36f);d.AddLine(prior,next,color,thickness);prior=next;}
            }
            for(float t=.20f;t<.91f;t+=.16f)
            {
                var q=WyrmSlidePoint(a,b,cell,pair.Key,t);var forward=Vector2.Normalize(WyrmSlidePoint(a,b,cell,pair.Key,t+.015f)-q);
                var side=new Vector2(-forward.Y,forward.X)*cell*.035f;
                d.AddLine(q-forward*cell*.035f+side,q+forward*cell*.035f,0xffc6e9ff,cell*.016f);
                d.AddLine(q-forward*cell*.035f-side,q+forward*cell*.035f,0xffc6e9ff,cell*.016f);
            }
            d.AddCircleFilled(b,cell*.17f,0xff362a25);d.AddCircle(b,cell*.17f,0xff9cc5ee,24,2*unit);
            d.AddTriangleFilled(b-new Vector2(cell*.075f,cell*.045f),b+new Vector2(cell*.075f,-cell*.045f),b+new Vector2(0,cell*.075f),0xffb9dcff);
            Badge($"LAND {pair.Value}",b+new Vector2(0,cell*.31f),0xffb9dcff,cell*.13f);
        }
        uint[] colors=[0xfffce653,0xff5ad0ff,0xff75e59f,0xffffa6c3,0xffbb86ff,0xff529cff,0xffffe8b9];
        int gateIndex=0;
        foreach(var pair in BoardGame.Waygates)
        {
            uint tint=colors[gateIndex];char letter=(char)('A'+gateIndex++);
            foreach(var (square,label) in new[]{(pair.Key,$"{letter} IN → {pair.Value}"),(pair.Value,$"{letter} OUT")})
            {
                var c=At(square);
                d.AddCircleFilled(c,cell*.35f,0x80273337);d.AddCircle(c,cell*.34f,tint,32,3*unit);
                d.AddCircle(c,cell*.38f,(tint&0xffffff)|0x40000000,32,4*unit);
                if(ClassicArt("waygate") is {} icon)d.AddImage(icon.Handle,c-new Vector2(cell*.32f),c+new Vector2(cell*.32f),Vector2.Zero,Vector2.One,tint);
                Badge(label,c+new Vector2(0,cell*.35f),tint,cell*.15f);
            }
        }
        foreach(var pair in BoardGame.WyrmSlides)
        {
            var a=At(pair.Key);
            if(ClassicArt("wyrm") is {} icon)d.AddImage(icon.Handle,a-new Vector2(cell*.34f),a+new Vector2(cell*.34f));
            Badge($"↓ {pair.Value}",a+new Vector2(0,cell*.35f),0xffb9dcff,cell*.16f);
        }
        for(int n=1;n<=100;n++)
        {
            var c=At(n);
            var label=c+new Vector2(-cell*.25f,-cell*.31f);
            d.AddRectFilled(label-new Vector2(cell*.21f,cell*.13f),label+new Vector2(cell*.21f,cell*.13f),0xc5222929,3*unit);
            PokerLabel(d,n.ToString(),label,cell*.25f,0xfff5edcc);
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
                var center=At(group.Key);
                if(motions[s] is {} motion)
                {
                    long t=motionTimes[s];int walk=WyrmWalkDuration(motion);
                    if(t<walk&&walk>0)
                    {
                        float progress=Math.Clamp(t/(float)walk,0,1);float square=motion.Start+(motion.Landing-motion.Start)*progress;
                        center=Vector2.Lerp(At((int)MathF.Floor(square)),At((int)MathF.Ceiling(square)),square-MathF.Floor(square));
                    }
                    else if(motion.Landing!=motion.End)
                    {
                        float progress=Math.Clamp((t-walk)/650f,0,1);
                        center=motion.End<motion.Landing?WyrmSlidePoint(At(motion.Landing),At(motion.End),cell,motion.Landing,progress):Vector2.Lerp(At(motion.Landing),At(motion.End),progress);
                    }
                }
                var c=center+new Vector2((i%columns-(columns-1)/2f)*tokenSize,(i/columns-(rows-1)/2f)*tokenSize+cell*.08f);
                var half=new Vector2(tokenSize*.5f);
                if(bravery[s]){d.AddCircle(c,tokenSize*.55f,0x80a7eaff,32,5*unit);d.AddCircle(c,tokenSize*.50f,0xff8ceaff,32,2*unit);}
                d.AddCircleFilled(c+new Vector2(0,tokenSize*.25f),tokenSize*.42f,ClassicPlayerColors[s]);
                DrawFig(d,view.Tokens[s],c-half,c+half);
                var badge=c+new Vector2(tokenSize*.32f,tokenSize*.32f);
                d.AddCircleFilled(badge,tokenSize*.19f,0xff17242c);
                PokerLabel(d,(s+1).ToString(),badge,tokenSize*.30f,0xffffffff);
            }
        }
    }
    private void DrawWyrmControls(BoardGameView state,WyrmView view,int[] positions,bool[] bravery,int viewer,bool canAct,bool rolling,long elapsed,float unit,float width,Func<int,string> player,Action<BoardMove> act)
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
            if(bravery[s])d.AddText(p+new Vector2(Math.Max(55*unit,width-80*unit),25*unit),0xff8ceaff,"Bravery");
            d.PopClipRect();
        }
        if(viewer>=0&&!view.HasRolled[viewer])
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
        ImGui.BeginDisabled(!canAct||view.Adventure?.Pending==true);
        using(fonts.Display?.Push())if(CyanButton("ROLL DICE",new Vector2(trayW,48*unit)))act(new("wyrm-roll"));
        ImGui.EndDisabled();
        if(view.Adventure is {} adventure)
        {
            ImGui.Spacing();AccentText("ADVENTURE DECK");
            ImGui.TextWrapped($"{adventure.Remaining} remaining · {adventure.Discarded} discarded{(adventure.Pending?" · 1 resolving":"")} · 30 total");
            if(adventure.Card is {} card&&(!rolling||adventure.CardRollNumber!=view.RollNumber))
            {
                ImGui.PushStyleColor(ImGuiCol.ChildBg,0xff352d24);ImGui.PushStyleColor(ImGuiCol.Border,0xff83b3e4);
                if(ImGui.BeginChild("##adventure-card",new Vector2(0,208*unit),true))
                {
                    ImGui.TextColored(0xffb9dcff,adventure.Pending?"RESOLVE ADVENTURE":"LAST ADVENTURE");
                    DisplayHeading(card.Title);
                    DrawWyrmCardArt(card.Effect,unit);
                    ImGui.TextWrapped(card.Description);
                    if(adventure.Pending)ImGui.TextWrapped($"{player(adventure.Drawer)} must choose an opponent.");
                    else ImGui.TextWrapped(adventure.Result);
                }
                ImGui.EndChild();ImGui.PopStyleColor(2);
                if(adventure.Pending&&viewer==adventure.Drawer)
                {
                    ImGui.BeginDisabled(!canAct);
                    foreach(int s in Enumerable.Range(0,state.SeatCount).Where(s=>s!=viewer&&!state.Conceded[s]))
                    {
                        ImGui.PushID(s);if(CyanButton($"Choose {player(s)}",new Vector2(trayW,32*unit)))act(new("wyrm-target",s));ImGui.PopID();
                    }
                    ImGui.EndDisabled();
                }
            }
            else ImGui.TextWrapped("Roll 3 or 6 to draw and immediately resolve an Adventure card.");
        }
        ImGui.TextWrapped("Reach 100 exactly. Match colored waygates; follow wyrm trails. A golden glow protects against the next wyrm.");
    }

    private void DrawWyrmCardArt(WyrmAdventureEffect effect,float unit)
    {
        var d=ImGui.GetWindowDrawList();var p=ImGui.GetCursorScreenPos();float h=65*unit;
        var center=p+new Vector2(ImGui.GetContentRegionAvail().X*.5f,h*.5f);
        ImGui.Dummy(new Vector2(0,h));
        d.AddCircleFilled(center,h*.44f,0xff443a30);d.AddCircle(center,h*.45f,0xff86b1cf,32,1.5f*unit);
        if(effect==WyrmAdventureEffect.Bravery)
        {
            var glass=center+new Vector2(0,5*unit);
            d.AddCircleFilled(glass,20*unit,0xff6bc6f3);d.AddCircle(glass,20*unit,0xffc5e5fa,32,2*unit);
            d.AddRectFilled(center-new Vector2(7*unit,24*unit),center+new Vector2(7*unit,-10*unit),0xff88b8ce,2*unit);
            d.AddRectFilled(center-new Vector2(10*unit,27*unit),center+new Vector2(10*unit,-21*unit),0xff4d77a8,2*unit);
            d.AddCircleFilled(glass-new Vector2(7*unit,6*unit),4*unit,0xafffffff);
        }
        else if(effect is WyrmAdventureEffect.NextWaygate or WyrmAdventureEffect.PreviousWyrm)
        {
            if(ClassicArt(effect==WyrmAdventureEffect.NextWaygate?"waygate":"wyrm") is {} art)d.AddImage(art.Handle,center-new Vector2(h*.43f),center+new Vector2(h*.43f));
        }
        else
        {
            string mark=effect==WyrmAdventureEffect.Swap?"↔":effect is WyrmAdventureEffect.Advance or WyrmAdventureEffect.OpponentAdvance?"↑":"↓";
            PokerLabel(d,mark,center,h*.67f,0xffb9dcff);
        }
    }
}

