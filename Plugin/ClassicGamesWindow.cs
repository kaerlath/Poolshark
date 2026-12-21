using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private string classicGameKey="";
    private long classicRevision=-1,fourAnimationEnds,wyrmAnimationEnds,wyrmAnimationAt,wyrmRollSeen=-1;
    private long wyrmBaseAnimationEnds,wyrmCardAnimationAt,wyrmCardResolutionSeen;
    private int classicSelected=-1,classicPromotionFrom=-1,classicPromotionTo=-1,fourAnimatedCell=-1;
    private string previousFourBoard="";
    private int airshipSelected,phantomTransport,phantomTarget=-1;
    private bool airshipVertical;
    private DiceMotion wyrmMotion;
    private const int WyrmDiceDuration=1250;
    private static readonly uint[] ClassicPlayerColors=[0xffe6ed8c,0xff7cb8f4,0xffeaaac9,0xffa1dca5,0xff76cff4,0xfff2b68a,0xff6974f4,0xffb87bf1];
    private static readonly string[] FigureLabels=["King","Queen","Guardian","Healer","Sky knight","Adventurer"];
    private static readonly string[] FleetArt=["flagship","dreadnought","cruiser","scout","interceptor"];
    private static readonly uint[] TravelColors=[0xffb0cae5,0xffa3c963,0xffed9bbb,0xffb0b5b6];
    private Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? ClassicArt(string name)
        =>textures.GetFromFile(Path.Combine(assetDirectory,"ClassicArt",name+".png")).GetWrapOrDefault();
    private void DrawFig(ImDrawListPtr draw,int figure,Vector2 min,Vector2 max,uint color=0xffffffff)
    {
        if(ClassicArt($"figure-{Math.Clamp(figure,0,11)}") is {} image)draw.AddImage(image.Handle,min,max,Vector2.Zero,Vector2.One,color);
        else PokerLabel(draw,FigureLabels[Math.Clamp(figure,0,11)%6][..1],(min+max)/2,(max.X-min.X)*.5f,0xfff3e8cc);
    }
    private static int ChessFigure(char piece)=>"KQRBNP".IndexOf(char.ToUpperInvariant(piece))+(char.IsUpper(piece)?0:6);
    private static string ClassicTitle(BoardGameKind kind)=>kind switch
    {
        BoardGameKind.Airship=>BoardGame.AirshipTitle,BoardGameKind.Crowns=>BoardGame.CrownsTitle,
        BoardGameKind.CrystalKings=>BoardGame.CrystalKingsTitle,BoardGameKind.AetherFour=>BoardGame.AetherFourTitle,
        BoardGameKind.Phantom=>BoardGame.PhantomTitle,_=>BoardGame.WyrmsTitle
    };
    private void DrawNewClassic(BoardGameView state,int viewer,bool canAct,float unit,string game,Func<int,string> player,Action<BoardMove> act)
    {
        long now=Environment.TickCount64;
        if(classicGameKey!=game)
        {
            classicGameKey=game;classicRevision=-1;classicSelected=-1;classicPromotionFrom=-1;classicPromotionTo=-1;
            airshipSelected=0;airshipVertical=false;phantomTransport=0;phantomTarget=-1;
            previousFourBoard="";fourAnimatedCell=-1;fourAnimationEnds=0;wyrmRollSeen=-1;wyrmAnimationEnds=0;
            wyrmBaseAnimationEnds=wyrmCardAnimationAt=wyrmCardResolutionSeen=0;
        }
        if(state.ActionRevision!=classicRevision)
        {
            classicRevision=state.ActionRevision;phantomTarget=-1;classicSelected=state.Classic?.Locked??-1;
            if(state.Kind==BoardGameKind.AetherFour&&state.Classic is {} four)
            {
                if(previousFourBoard.Length==42)
                {
                    fourAnimatedCell=Enumerable.Range(0,42).FirstOrDefault(i=>previousFourBoard[i]=='.'&&four.Board[i]!='.',-1);
                    if(fourAnimatedCell>=0)fourAnimationEnds=now+360;
                }
                previousFourBoard=four.Board;
            }
        }
        if(state.Wyrms is {RollNumber:>0} wyrm&&wyrm.RollNumber!=wyrmRollSeen)
        {
            wyrmRollSeen=wyrm.RollNumber;wyrmAnimationAt=now;
            PlayDiceRollSound(1);
            uint seed=2166136261;foreach(char ch in game)seed=unchecked((seed^ch)*16777619);
            seed=unchecked((seed^(uint)wyrm.RollNumber)*16777619);
            wyrmMotion=DiceMotion.For(state.DiceRoll?.Seed??seed,0,1,WyrmDiceDuration);
            wyrmBaseAnimationEnds=now+WyrmDiceDuration+WyrmMotionDuration(new(wyrm.Rider,wyrm.Start,wyrm.Landing,wyrm.End,wyrm.BraverySpent));
            wyrmAnimationEnds=wyrmBaseAnimationEnds;
        }
        if(state.Wyrms?.Adventure is {ResolutionNumber:>0} adventure&&adventure.ResolutionNumber!=wyrmCardResolutionSeen)
        {
            wyrmCardResolutionSeen=adventure.ResolutionNumber;
            if(adventure.CardRollNumber==state.Wyrms.RollNumber&&adventure.Movements.Length>0)
            {
                wyrmCardAnimationAt=Math.Max(now,wyrmBaseAnimationEnds);
                wyrmAnimationEnds=wyrmCardAnimationAt+adventure.Movements.Max(WyrmMotionDuration);
            }
        }
        bool animating=state.Kind==BoardGameKind.Wyrms&&now<wyrmAnimationEnds||state.Kind==BoardGameKind.AetherFour&&now<fourAnimationEnds;
        DisplayHeading(ClassicTitle(state.Kind));
        AccentText(state.Finished?BoardResultHeading(state,state.CompletedViewer??viewer,player):state.Turn==viewer?"Your turn":$"{player(state.Turn)} to play");
        string status=state.Kind==BoardGameKind.Wyrms&&animating?"Rolling and travelling…":state.Message;
        if(state.Classic is not null||state.Fleet is not null||state.Wyrms is not null)
        {
            // Keep the board at a fixed vertical offset while moves and status text change.
            if(ImGui.BeginChild("##strategy-status",new Vector2(0,2*ImGui.GetTextLineHeightWithSpacing()),false,ImGuiWindowFlags.NoScrollbar|ImGuiWindowFlags.NoScrollWithMouse))
            {
                ImGui.TextWrapped(status);
                if(ImGui.IsItemHovered()&&status.Length>0)ImGui.SetTooltip(status);
            }
            ImGui.EndChild();
        }
        else ImGui.TextWrapped(status);
        canAct&=!animating;
        if(ImGui.BeginChild("##new-classic-layout",Vector2.Zero,false))
        {
            if(state.Fleet is {} fleet)DrawAirshipCommand(state,fleet,viewer,canAct,unit,player,act);
            else if(state.Phantom is {} phantom)DrawPhantomGame(state,phantom,viewer,canAct,unit,player,act);
            else if(state.Wyrms is {} race)DrawWyrmGame(state,race,viewer,canAct,now,unit,player,act);
            else if(state.Classic is {} grid)DrawStrategyGame(state,grid,viewer,canAct,now,unit,player,act);
        }
        ImGui.EndChild();
    }
    private static Vector2 ClassicLayoutBudget(float unit)
    {
        // The available content width changes when ImGui adds a scrollbar. Base
        // both the breakpoint and the canvas on a stable window-width budget.
        var style=ImGui.GetStyle();
        var window=ImGui.GetWindowSize();
        return new(Math.Max(1,window.X-2*style.WindowPadding.X-style.ScrollbarSize-2*unit),Math.Max(1,window.Y-2*style.WindowPadding.Y));
    }
    private void DrawStrategyGame(BoardGameView state,ClassicGridView view,int viewer,bool canAct,long now,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        var budget=ClassicLayoutBudget(unit);
        float layoutWidth=budget.X,layoutHeight=budget.Y;
        bool wide=layoutWidth>=790*unit;
        if(wide&&ImGui.BeginTable("##strategy-columns",2,ImGuiTableFlags.SizingStretchProp,new Vector2(layoutWidth,0)))
        {
            ImGui.TableSetupColumn("Board",ImGuiTableColumnFlags.WidthStretch,2.5f);
            ImGui.TableSetupColumn("Match",ImGuiTableColumnFlags.WidthStretch,1);
            ImGui.TableNextColumn();DrawStrategyBoard(state,view,canAct,now,unit,ImGui.GetContentRegionAvail().X,layoutHeight,act);
            ImGui.TableNextColumn();DrawStrategyDetails(state,view,viewer,canAct,unit,player,act);ImGui.EndTable();
        }
        else{DrawStrategyBoard(state,view,canAct,now,unit,layoutWidth,layoutHeight,act);DrawStrategyDetails(state,view,viewer,canAct,unit,player,act);}
    }
    private void DrawStrategyBoard(BoardGameView state,ClassicGridView view,bool canAct,long now,float unit,float width,float height,Action<BoardMove> act)
    {
        bool four=state.Kind==BoardGameKind.AetherFour,chessGame=state.Kind==BoardGameKind.Crowns;
        int columns=four?7:8,rows=four?6:8;
        // The invisible input canvas includes 20 units of outer padding. Allow
        // space for it and the instruction line before choosing a square size.
        float captionHeight=ImGui.GetTextLineHeightWithSpacing()+ImGui.GetStyle().ItemSpacing.Y;
        float size=Math.Max(1,MathF.Floor(Math.Min((width-20*unit)/columns,(height-20*unit-captionHeight-4*unit)/rows)));
        var origin=ImGui.GetCursorScreenPos()+new Vector2(10*unit);
        var dims=new Vector2(columns*size,rows*size);var draw=ImGui.GetWindowDrawList();
        ImGui.InvisibleButton("##strategy-map",dims+new Vector2(20*unit));
        draw.AddRectFilled(origin-new Vector2(8*unit),origin+dims+new Vector2(8*unit),0xff354b56,6*unit);
        draw.AddRect(origin-new Vector2(8*unit),origin+dims+new Vector2(8*unit),0xffa2cbe3,6*unit,ImDrawFlags.None,2*unit);
        draw.PushClipRect(origin,origin+dims,true);
        for(int i=0;i<view.Board.Length;i++)
        {
            int r=i/columns,c=i%columns;var p=origin+new Vector2(c,r)*size;var max=p+new Vector2(size);var center=(p+max)*.5f;
            bool dark=((r+c)&1)==1,selected=i==classicSelected,legal=canAct&&view.Legal.Any(m=>four?m.From==c:m.From==classicSelected&&m.To==i);
            if(four)
            {
                draw.AddRectFilledMultiColor(p,max,0xff665242,0xff483c2f,0xff3e392e,0xff515040);
                draw.AddCircleFilled(center,size*.42f,0xff172d39,24);draw.AddCircle(center,size*.44f,0xff9a9f8e,24,1.2f*unit);
                if(view.WinnersLine.Contains(i))draw.AddCircle(center,size*.46f,0xffa9e8ff,24,3*unit);
            }
            else
            {
                uint a=dark?0xff5a7162:0xffc4d4e8,b=dark?0xff393c2b:0xffa6c3d6;
                if(chessGame&&dark){a=0xff76614a;b=0xff504032;}
                draw.AddRectFilledMultiColor(p,max,a,b,a,b);
                if(chessGame){var z=size*.24f;draw.AddQuad(center-new Vector2(0,z),center+new Vector2(z,0),center+new Vector2(0,z),center-new Vector2(z,0),dark?0x507db9beu:0x506a8caau);}
                draw.AddRect(p,max,0x507b8e89);
                if(r==7)PokerLabel(draw,((char)('a'+c)).ToString(),max-new Vector2(6*unit,6*unit),9*unit,dark?0xffeeeecc:0xff334750);
                if(c==0)PokerLabel(draw,(8-r).ToString(),p+new Vector2(6*unit,6*unit),9*unit,dark?0xffeeeecc:0xff334750);
                if(selected)draw.AddRect(p+new Vector2(2*unit),max-new Vector2(2*unit),0xffa5e6ff,1,ImDrawFlags.None,3*unit);
                if(legal)draw.AddCircleFilled(center,size*.12f,0xff9de3b9,20);
            }
            char piece=view.Board[i];if(piece=='.')continue;
            if(chessGame)
            {
                DrawFig(draw,ChessFigure(piece),p+new Vector2(size*.035f),max-new Vector2(size*.035f));
                if(size>=35*unit)PokerLabel(draw,char.ToUpperInvariant(piece).ToString(),p+new Vector2(size*.86f,size*.12f),9*unit,0xfff4d7a1);
            }
            else
            {
                bool cyan=char.ToLowerInvariant(piece)=='c';float radius=size*(four?.38f:.35f);
                var cp=center;
                if(four&&i==fourAnimatedCell&&now<fourAnimationEnds)cp.Y-=((fourAnimationEnds-now)/360f)*r*size;
                uint color=cyan?0xffddc76b:0xff6c91ef;
                if(view.Captured.Contains(i))color=(color&0x00ffffff)|0x66000000;
                draw.AddCircleFilled(cp+new Vector2(0,3*unit),radius,0x66000000,28);
                draw.AddCircleFilled(cp,radius,color,28);draw.AddCircle(cp,radius*.83f,0xffe7ebeb,28,1.2f*unit);
                draw.AddQuadFilled(cp-new Vector2(0,radius*.75f),cp+new Vector2(radius*.7f,0),cp+new Vector2(0,radius*.75f),cp-new Vector2(radius*.7f,0),0x55ffffff);
                draw.AddCircleFilled(cp-new Vector2(radius*.25f),radius*.15f,0x99ffffff,12);
                if(!four&&char.IsUpper(piece))PokerLabel(draw,"K",cp,radius*.85f,0xff243242);
            }
        }
        draw.PopClipRect();
        if(canAct&&ImGui.IsItemHovered()&&ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            var mouse=ImGui.GetMousePos()-origin;int c=(int)MathF.Floor(mouse.X/size),r=(int)MathF.Floor(mouse.Y/size);
            if(c>=0&&c<columns&&r>=0&&r<rows)
            {
                int pos=r*columns+c;
                if(four){if(view.Legal.Any(m=>m.From==c))act(new("four-drop",c));}
                else
                {
                    var options=view.Legal.Where(m=>m.From==classicSelected&&m.To==pos).ToArray();
                    if(options.Length>0)
                    {
                        if(chessGame&&options.Any(m=>m.Promotion>0)){classicPromotionFrom=classicSelected;classicPromotionTo=pos;ImGui.OpenPopup("Promote figurine");}
                        else act(new(chessGame?"chess-move":"check-move",classicSelected,Color:pos));
                    }
                    else if(view.Locked<0&&view.Legal.Any(m=>m.From==pos))classicSelected=pos;
                }
            }
        }
        if(ImGui.BeginPopup("Promote figurine"))
        {
            foreach(var (type,label) in new[]{(1,"Queen"),(2,"Rook"),(3,"Bishop"),(4,"Knight")})
                if(ImGui.Button(label)){act(new("chess-move",classicPromotionFrom,Color:classicPromotionTo,Promotion:type));classicPromotionFrom=classicPromotionTo=-1;ImGui.CloseCurrentPopup();}
            ImGui.EndPopup();
        }
        if(view.Locked>=0)AccentText("CONTINUE JUMP · use the same crystal");
        else if(view.Check)AccentText("CHECK");
        else ImGui.TextDisabled(four?"Select any open column.":chessGame?"Select a figurine and its highlighted destination.":"Captures and consecutive jumps are mandatory.");
    }
    private void DrawStrategyDetails(BoardGameView state,ClassicGridView view,int viewer,bool canAct,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        AccentText("PLAYERS");
        for(int i=0;i<state.SeatCount;i++)
        {
            ImGui.TextColored(ClassicPlayerColors[i],player(i));
            ImGui.TextWrapped(state.Kind==BoardGameKind.Crowns?(i==0?"Gold Legion":"Obsidian Host"):state.Kind==BoardGameKind.CrystalKings?(i==0?"Azure crystals":"Amber crystals"):(i==0?"Azure crystals":"Ember crystals"));
        }
        if(state.Kind==BoardGameKind.Crowns)
        {
            ImGui.Separator();AccentText("PIECE GUIDE");
            for(int i=0;i<6;i++)
            {
                if(i%3!=0)ImGui.SameLine();
                var p=ImGui.GetCursorScreenPos();float size=Math.Min(60*unit,ImGui.GetContentRegionAvail().X/Math.Max(1,3-i%3)-4*unit);
                ImGui.Dummy(new Vector2(size,size+16*unit));DrawFig(ImGui.GetWindowDrawList(),i,p,p+new Vector2(size));
                PokerLabel(ImGui.GetWindowDrawList(),new[]{"King","Queen","Rook","Bishop","Knight","Pawn"}[i],p+new Vector2(size/2,size+7*unit),10*unit,0xffd8dbd8);
            }
        }
        if(state.Kind is BoardGameKind.Crowns or BoardGameKind.CrystalKings&&!state.Finished&&viewer>=0)
        {
            ImGui.Separator();
            if(view.DrawOffer>=0&&view.DrawOffer!=viewer)
            {
                ImGui.TextWrapped($"{player(view.DrawOffer)} offers a draw.");
                if(ImGui.Button("Accept draw"))act(new("accept-draw"));ImGui.SameLine();if(ImGui.Button("Decline"))act(new("decline-draw"));
            }
            else if(view.DrawOffer<0&&ImGui.Button("Offer draw"))act(new("offer-draw"));
        }
        ImGui.Separator();AccentText("MATCH FEED");
        if(ImGui.BeginChild("##strategy-feed",new(0,180*unit),true))
            foreach(var line in view.History.Reverse())ImGui.TextWrapped(line);
        ImGui.EndChild();
    }

    private void DrawAirshipCommand(BoardGameView state,FleetView view,int viewer,bool canAct,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        bool setup=!view.Ready.All(x=>x);int own=viewer>=0?viewer:0,enemy=1-own;
        var budget=ClassicLayoutBudget(unit);
        AccentText(setup?"FLEET DEPLOYMENT":"FIRE CONTROL");
        for(int i=0;i<2;i++){if(i>0)ImGui.SameLine();ImGui.TextColored(ClassicPlayerColors[i],$"{player(i)} · {view.Remaining[i]}/5 vessels{(view.Ready[i]?"":" · preparing")}");}
        bool wide=budget.X>=700*unit;
        float chartWidth=wide?budget.X/2-2*ImGui.GetStyle().CellPadding.X:budget.X;
        // Both charts use the same fixed cell size, independent of scroll position,
        // whose turn it is, or how tall the first chart happens to be.
        float cell=Math.Max(1,MathF.Floor(Math.Min((chartWidth-20*unit)/10,Math.Max(22*unit,(budget.Y-190*unit)/10))));
        if(wide&&ImGui.BeginTable("##airship-charts",2,ImGuiTableFlags.SizingStretchSame,new Vector2(budget.X,0)))
        {
            ImGui.TableNextColumn();DrawFleetChart(view,own,viewer,setup,canAct,unit,cell,player,act);
            ImGui.TableNextColumn();DrawFleetChart(view,enemy,viewer,setup,canAct,unit,cell,player,act);ImGui.EndTable();
        }
        else{DrawFleetChart(view,own,viewer,setup,canAct,unit,cell,player,act);DrawFleetChart(view,enemy,viewer,setup,canAct,unit,cell,player,act);}
        AccentText("FLEET MANIFEST");
        if(view.OwnFleet is {} ownFleet)
        {
            float spacing=ImGui.GetStyle().ItemSpacing.X;
            int cardsPerRow=Math.Clamp((int)((budget.X+spacing)/(120*unit+spacing)),1,5);
            float w=Math.Max(1,Math.Min(170*unit,(budget.X-(cardsPerRow-1)*spacing)/cardsPerRow));
            for(int i=0;i<5;i++)
            {
                if(i%cardsPerRow!=0)ImGui.SameLine();
                var ship=ownFleet[i];
                if(ImGui.Selectable($"{BoardGame.FleetNames[i]}##fleet{i}",airshipSelected==i,ImGuiSelectableFlags.None,new(w,50*unit))){airshipSelected=i;airshipVertical=ship.Vertical;}
                var p=ImGui.GetItemRectMin();var draw=ImGui.GetWindowDrawList();if(ClassicArt(FleetArt[i]) is {} art)draw.AddImage(art.Handle,p+new Vector2(4*unit,16*unit),p+new Vector2(w-4*unit,39*unit));
                int damage=BoardGame.ShipCells(ship).Count(c=>view.Shots[own][c]==2);
                for(int k=0;k<BoardGame.FleetLengths[i];k++){float segment=(w-14*unit)/BoardGame.FleetLengths[i];var a=p+new Vector2(7*unit+k*segment,43*unit);draw.AddRectFilled(a,a+new Vector2(segment-2*unit,4*unit),k<damage?0xff6270d5:0xffccd68a);}
            }
            if(setup)
            {
                ImGui.BeginDisabled(!canAct||view.Ready[own]);
                ImGui.Checkbox("Vertical placement",ref airshipVertical);ImGui.SameLine();
                if(ImGui.Button("Randomize fleet"))act(new("fleet-random"));
                ImGui.SameLine();if(CyanButton("Deploy fleet"))act(new("fleet-ready"));
                ImGui.EndDisabled();ImGui.TextWrapped("Select a vessel, choose orientation, then click its starting sector on your chart.");
            }
            else ImGui.TextWrapped("Click an untested sector on the hostile chart to fire the aether cannon.");
        }
        else ImGui.TextDisabled("Unrevealed vessel positions are private.");
    }
    private void DrawFleetChart(FleetView view,int seat,int viewer,bool setup,bool canAct,float unit,float cell,Func<int,string> player,Action<BoardMove> act)
    {
        AccentText(viewer<0?player(seat):seat==viewer?"FRIENDLY AIRSPACE":"HOSTILE AIRSPACE");
        var p=ImGui.GetCursorScreenPos()+new Vector2(16*unit,16*unit);var end=p+new Vector2(cell*10);var draw=ImGui.GetWindowDrawList();
        ImGui.InvisibleButton($"##fleet-chart{seat}",new Vector2(cell*10+16*unit));
        draw.AddRectFilledMultiColor(p,end,0xff634937,0xff523c22,0xff392b22,0xff51423a);
        for(int i=0;i<=10;i++){draw.AddLine(p+new Vector2(i*cell,0),p+new Vector2(i*cell,10*cell),0x80c7c4a4);draw.AddLine(p+new Vector2(0,i*cell),p+new Vector2(10*cell,i*cell),0x80c7c4a4);}
        for(int i=0;i<10;i++){PokerLabel(draw,((char)('A'+i)).ToString(),p+new Vector2((i+.5f)*cell,-8*unit),10*unit,0xffd4ded5);PokerLabel(draw,(i+1).ToString(),p+new Vector2(-8*unit,(i+.5f)*cell),10*unit,0xffd4ded5);}
        Vector2 At(int index)=>p+new Vector2(index%10,index/10)*cell;
        var ships=seat==viewer&&view.OwnFleet is {} own?own:view.Sunk[seat];
        foreach(var ship in ships)
        {
            var a=At(ship.Cell)+new Vector2(cell/2);
            float length=BoardGame.FleetLengths[ship.Type]*cell;
            var center=a+(ship.Vertical?new Vector2(0,(length-cell)/2):new Vector2((length-cell)/2,0));
            if(ClassicArt(FleetArt[ship.Type]) is {} art)
            {
                var x=ship.Vertical?new Vector2(0,length*.48f):new Vector2(length*.48f,0);
                var y=ship.Vertical?new Vector2(-cell*.39f,0):new Vector2(0,cell*.39f);
                draw.AddImageQuad(art.Handle,center-x-y,center+x-y,center+x+y,center-x+y,Vector2.Zero,Vector2.UnitX,Vector2.One,Vector2.UnitY);
            }
            else foreach(int index in BoardGame.ShipCells(ship))draw.AddRectFilled(At(index)+new Vector2(3*unit),At(index)+new Vector2(cell-3*unit),0xff8da1a1,3*unit);
        }
        for(int i=0;i<100;i++)
        {
            int shot=view.Shots[seat][i];if(shot==0)continue;var center=At(i)+new Vector2(cell/2);
            if(shot==1)draw.AddCircle(center,cell*.16f,0xffcbb69f,16,2*unit);
            else
            {
                draw.AddCircleFilled(center,cell*.30f,0xff6658cc,20);
                for(int j=0;j<4;j++){float angle=j*MathF.PI/4;var d=new Vector2(MathF.Cos(angle),MathF.Sin(angle))*cell*.3f;draw.AddLine(center-d,center+d,0xffbbd9ff,2*unit);}
            }
        }
        if(ImGui.IsItemHovered())
        {
            var m=(ImGui.GetMousePos()-p)/cell;int x=(int)MathF.Floor(m.X),y=(int)MathF.Floor(m.Y);
            if(x is >=0 and <10&&y is >=0 and <10)
            {
                int index=y*10+x;draw.AddRect(At(index),At(index)+new Vector2(cell),0xffadeaff,0,ImDrawFlags.None,2*unit);
                ImGui.SetTooltip($"{(char)('A'+x)}{y+1} · "+(view.Shots[seat][index]==0?"Unfired":view.Shots[seat][index]==1?"Miss":"Hit"));
                if(canAct&&ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                {
                    if(setup&&seat==viewer&&!view.Ready[seat])act(new("fleet-place",airshipSelected,Color:index,LastCall:airshipVertical));
                    else if(!setup&&seat!=viewer&&view.Shots[seat][index]==0)act(new("fleet-fire",index));
                }
            }
        }
        draw.AddRect(p,end,0xffb1c6da);
    }
}

