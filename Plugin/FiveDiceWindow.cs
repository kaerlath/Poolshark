using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private sealed record TraySkin(string Name,string? File,uint Face,uint Edge,bool LightPips);
    private static readonly TraySkin[] TraySkins=
    [
        new("Prismatic Night","prismatic-night",0xff392422,0xff73c0e5,true),
        new("Moonstone Marble","moonstone-marble",0xffecdfd4,0xff9b8072,false),
        new("Crimson Velvet","crimson-velvet",0xff302556,0xff7c9ccd,true),
        new("Obsidian Relic","obsidian-relic",0xff272526,0xff68a9d2,true),
        new("Elderwood","elderwood",0xff334858,0xff85adce,true),
        new("Classic Ivory",null,0xfff1e8d8,0xff8c755a,false)
    ];
    private static readonly (string Name,uint Felt,uint Rim)[] TrayFelts=
    [
        ("Burgundy",0xff222048,0xff655395),
        ("Classic Green",0xff304b30,0xff688468),
        ("Midnight Blue",0xff43271a,0xff795845),
        ("Charcoal",0xff37322f,0xff736960)
    ];

    private const int DiceRollDuration=1450;
    private long diceAnimationEnd;
    private (string Game,int Turn,int Rolls) diceTrayState;
    private readonly DiceMotion[] diceMotions=new DiceMotion[5];

    private void DrawFiveDice(BoardGameView state,int viewer,bool canAct,float unit,string game,bool waiting,Func<int,string> player,Action<BoardMove> act)
    {
        long now=Environment.TickCount64;
        var key=(game,state.Turn,state.Rolls);
        if(diceTrayState!=key)
        {
            bool newRoll=diceTrayState.Game==game&&state.Rolls>0&&
                (diceTrayState.Turn!=state.Turn||state.Rolls>diceTrayState.Rolls);
            diceTrayState=key;
            diceAnimationEnd=newRoll&&state.DiceHeld!=31?now+DiceRollDuration:0;
            uint seed=(uint)Random.Shared.NextInt64(0,1L<<32);
            int rollingCount=Enumerable.Range(0,5).Count(i=>(state.DiceHeld&(1<<i))==0);
            int index=0;
            for(int i=0;i<5;i++)
                if((state.DiceHeld&(1<<i))==0)diceMotions[i]=DiceMotion.For(seed,index++,rollingCount,DiceRollDuration);
            if(newRoll)boardHeld=state.DiceHeld;
        }
        bool rolling=now<diceAnimationEnd;
        float trayHeight=152*unit;
        DisplayHeading("Five Dice");
        DrawFiveDiceStatus(state,viewer,waiting,rolling,unit,player);
        DrawFiveDiceScorecard(state,viewer,canAct,rolling,unit,player,act);
        ImGui.Spacing();
        AccentText("DICE TRAY");
        if(ImGui.GetContentRegionAvail().X>=475*unit)ImGui.SameLine();
        int skinIndex=Math.Clamp(settings.FiveDiceSkin,0,TraySkins.Length-1);
        int feltIndex=Math.Clamp(settings.FiveDiceFelt,0,TrayFelts.Length-1);
        ImGui.SetNextItemWidth(145*unit);
        if(ImGui.BeginCombo("Dice finish",TraySkins[skinIndex].Name))
        {
            for(int i=0;i<TraySkins.Length;i++)
                if(ImGui.Selectable(TraySkins[i].Name,i==skinIndex)){skinIndex=settings.FiveDiceSkin=i;saveSettings();}
            ImGui.EndCombo();
        }
        if(ImGui.GetContentRegionAvail().X>=475*unit)ImGui.SameLine();
        ImGui.SetNextItemWidth(120*unit);
        if(ImGui.BeginCombo("Tray felt",TrayFelts[feltIndex].Name))
        {
            for(int i=0;i<TrayFelts.Length;i++)
                if(ImGui.Selectable(TrayFelts[i].Name,i==feltIndex)){feltIndex=settings.FiveDiceFelt=i;saveSettings();}
            ImGui.EndCombo();
        }
        var skin=TraySkins[skinIndex];
        var felt=TrayFelts[feltIndex];
        var texture=skin.File is { } file
            ? textures.GetFromFile(Path.Combine(assetDirectory,"DiceSkins",file+".png")).GetWrapOrDefault()
            : null;
        var origin=ImGui.GetCursorScreenPos();
        float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin,origin+new Vector2(width,trayHeight),felt.Felt,10*unit);
        draw.AddRect(origin,origin+new Vector2(width,trayHeight),felt.Rim,10*unit);
        draw.AddRect(origin+new Vector2(5*unit),origin+new Vector2(width-5*unit,trayHeight-5*unit),felt.Rim,7*unit);
        for(int i=0;i<144;i++)
        {
            float x=((i*193)%149)/149f,y=((i*107)%151)/151f;
            var grain=origin+new Vector2(9*unit+x*Math.Max(0,width-18*unit),9*unit+y*(trayHeight-18*unit));
            draw.AddCircleFilled(grain,.65f*unit,i%2==0?0x14ffffffu:0x21000000u,5);
        }
        float stride=Math.Min(width/5.5f,133*unit);
        float size=Math.Min(stride*.68f,82*unit);
        var cell=new Vector2(stride,trayHeight);
        var faces=state.Finished?state.FinalDice??state.Dice!:state.Dice!;
        float elapsed=DiceRollDuration-(diceAnimationEnd-now);
        draw.PushClipRect(origin,origin+new Vector2(width,trayHeight),true);
        for(int i=0;i<5;i++)
        {
            var center=origin+new Vector2(width/2+(i-2)*stride,trayHeight*.50f);
            bool held=(boardHeld&(1<<i))!=0;
            bool animated=rolling&&(state.DiceHeld&(1<<i))==0;
            ImGui.SetCursorScreenPos(center-new Vector2(size/2));
            ImGui.BeginDisabled(!canAct||rolling||state.Rolls is 0 or >=3);
            if(ImGui.InvisibleButton($"##die-{i}",new(size)))boardHeld^=1<<i;
            ImGui.EndDisabled();
            var motion=diceMotions[i];
            float progress=animated?motion.Progress(elapsed):1;
            var offset=animated?motion.Offset(progress,cell):Vector2.Zero;
            var rotation=animated?motion.Rotation(progress,Quaternion.Identity):Quaternion.Identity;
            draw.AddCircleFilled(center+new Vector2(offset.X,8*unit),size*.43f,0x400f1812);
            DrawTrayDie(draw,center+offset,size,faces[i],rotation,held&&!animated,skin,texture);
            if(held&&!animated)
                PokerLabel(draw,"HELD",center+new Vector2(0,size*.61f),Math.Min(13*unit,size*.2f),0xffc4f5f5);
        }
        draw.PopClipRect();
        ImGui.SetCursorScreenPos(origin+new Vector2(0,trayHeight+6*unit));
        if(state.Finished)
        {
            ImGui.TextDisabled(state.FinalDice is null?"Match complete.":"Final scored roll.");
            return;
        }
        ImGui.BeginDisabled(!canAct||rolling||state.Rolls>=3||state.Rolls>0&&boardHeld==31);
        if(CyanButton(state.Rolls==0?"Roll dice":state.Rolls==3?"No rolls left":$"Roll again ({3-state.Rolls} left)"))act(new("roll",boardHeld));
        ImGui.EndDisabled();
        ImGui.SameLine();
        ImGui.TextDisabled(rolling?"Rolling…":"Click a die to hold it. Use Score to assign the roll.");
    }

    private static void DrawFiveDiceStatus(BoardGameView state,int viewer,bool waiting,bool rolling,float unit,Func<int,string> player)
    {
        string heading=state.Finished
            ?state.Winners.Length==0?"Match complete":state.Winners.Length>1?"Tie":state.Winners[0]==viewer?"You win":$"{player(state.Winners[0])} wins"
            :waiting?"Waiting for players":state.Turn==viewer?"Your turn":$"{player(state.Turn)} to play";
        string detail=state.Finished
            ?string.Join("  /  ",state.Winners.Take(2).Select(i=>$"{player(i)} · {state.Totals[i]} points"))
            :rolling?"Rolling dice":$"Rolls used · {state.Rolls} / 3";
        var p=ImGui.GetCursorScreenPos();
        float width=ImGui.GetContentRegionAvail().X;
        uint accent=state.Finished?0xffa4dcff:CircuitCyan;
        var draw=ImGui.GetWindowDrawList();
        float height=ImGui.GetTextLineHeight()*2+16*unit;
        draw.AddRectFilled(p,p+new Vector2(width,height),state.Finished?0xff212d39:0xff382d1b,5*unit);
        draw.AddRect(p,p+new Vector2(width,height),state.Finished?0xff4176a2:0xff655734,5*unit);
        draw.AddRectFilled(p,p+new Vector2(3*unit,height),accent,2*unit);
        ImGui.SetCursorScreenPos(p+new Vector2(12*unit,5*unit));
        ImGui.TextColored(ImGui.ColorConvertU32ToFloat4(accent),heading);
        ImGui.SetCursorScreenPos(p+new Vector2(12*unit,7*unit+ImGui.GetTextLineHeight()));
        ImGui.TextUnformatted(detail);
        ImGui.SetCursorScreenPos(p+new Vector2(0,height+8*unit));
        ImGui.Dummy(Vector2.Zero);
    }

    private static void DrawFiveDiceScorecard(BoardGameView state,int viewer,bool canAct,bool rolling,float unit,
        Func<int,string> player,Action<BoardMove> act)
    {
        AccentText("SCORECARD");
        float height=Math.Min(17*(ImGui.GetTextLineHeight()+2*ImGui.GetStyle().CellPadding.Y)+2*ImGui.GetStyle().WindowPadding.Y+4*unit,Math.Max(130*unit,ImGui.GetContentRegionAvail().Y-213*unit));
        ImGui.PushStyleColor(ImGuiCol.ChildBg,0xff292017);
        ImGui.PushStyleColor(ImGuiCol.TableHeaderBg,0xff403325);
        ImGui.PushStyleColor(ImGuiCol.TableBorderLight,0xff423527);
        ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt,0xff30251a);
        if(ImGui.BeginChild("##dice-scorecard",new(0,height),true))
        {
            if(ImGui.BeginTable("##dice-scores",state.SeatCount+1,ImGuiTableFlags.BordersInnerH|ImGuiTableFlags.RowBg))
            {
                ImGui.TableSetupColumn("Category",ImGuiTableColumnFlags.WidthStretch,state.SeatCount<=2?1.7f:1.25f);
                for(int i=0;i<state.SeatCount;i++)ImGui.TableSetupColumn($"{player(i)}##seat-{i}",ImGuiTableColumnFlags.WidthStretch,1);
                ImGui.TableHeadersRow();
                for(int row=0;row<BoardGame.DiceCategories.Count;row++)
                {
                    if(row is 0 or 6)
                    {
                        ImGui.TableNextRow();
                        ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0,0xff241910);
                        ImGui.TableNextColumn();
                        ImGui.TextDisabled(row==0?"NUMBER SCORES":"COMBINATIONS");
                    }
                    ImGui.TableNextRow();ImGui.TableNextColumn();ImGui.TextUnformatted(BoardGame.DiceCategories[row]);
                    for(int i=0;i<state.SeatCount;i++)
                    {
                        ImGui.TableNextColumn();
                        if(i==viewer)ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg,0xff42301f);
                        int? score=state.Cards![i][row];
                        if(i==viewer&&canAct&&state.Rolls>0&&!score.HasValue)
                        {
                            ImGui.PushStyleColor(ImGuiCol.Button,0xff4c4319);
                            ImGui.PushStyleColor(ImGuiCol.ButtonHovered,0xff685b27);
                            ImGui.PushStyleColor(ImGuiCol.ButtonActive,0xff786637);
                            ImGui.BeginDisabled(rolling);
                            string label=rolling?"Score":$"Score {BoardGame.DiceScore(state.Dice!,row)}";
                            if(ImGui.SmallButton($"{label}##dice-score-{row}"))act(new("score",row));
                            ImGui.EndDisabled();
                            ImGui.PopStyleColor(3);
                        }
                        else ImGui.TextUnformatted(score?.ToString()??"—");
                    }
                }
                ImGui.TableNextRow();
                ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0,0xff403325);
                ImGui.TableNextColumn();ImGui.TextUnformatted("TOTAL");
                foreach(int total in state.Totals)
                {
                    ImGui.TableNextColumn();ImGui.TextUnformatted(total.ToString());
                }
                ImGui.EndTable();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(4);
    }

    private static void DrawTrayDie(ImDrawListPtr draw,Vector2 center,float size,int face,Quaternion rotation,bool held,TraySkin skin,Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? texture)
    {
        if(face==0)
        {
            draw.AddRect(center-new Vector2(size/2),center+new Vector2(size/2),0xff91b39f,6);
            return;
        }
        int adjacent=Enumerable.Range(1,6).First(n=>n!=face&&n!=7-face);
        int top=Enumerable.Range(1,6).First(n=>n!=face&&n!=7-face&&n!=adjacent&&n!=7-adjacent);
        DrawFace(Vector3.UnitZ,Vector3.UnitX,Vector3.UnitY,face,skin.Face);
        DrawFace(-Vector3.UnitZ,-Vector3.UnitX,Vector3.UnitY,7-face,0xffdbd0bd);
        DrawFace(Vector3.UnitX,-Vector3.UnitZ,Vector3.UnitY,adjacent,0xffc4b89f);
        DrawFace(-Vector3.UnitX,Vector3.UnitZ,Vector3.UnitY,7-adjacent,0xffc4b89f);
        DrawFace(-Vector3.UnitY,Vector3.UnitX,Vector3.UnitZ,top,0xffe6dcca);
        DrawFace(Vector3.UnitY,Vector3.UnitX,-Vector3.UnitZ,7-top,0xffaa9e87);

        Vector2 Project(Vector3 point)
        {
            var p=Vector3.Transform(point,rotation);
            return center+new Vector2(p.X,p.Y)*(size*.5f);
        }
        void DrawFace(Vector3 normal,Vector3 right,Vector3 down,int value,uint color)
        {
            if(Vector3.Transform(normal,rotation).Z<=.001f)return;
            var a=Project(normal-right-down);
            var b=Project(normal+right-down);
            var c=Project(normal+right+down);
            var d=Project(normal-right+down);
            draw.AddQuadFilled(a,b,c,d,skin.File is null?color:skin.Face);
            if(texture is not null)
                draw.AddImageQuad(texture.Handle,a,b,c,d,Vector2.Zero,Vector2.UnitX,Vector2.One,Vector2.UnitY,
                    normal.Z>0?0xffffffff:0xffd1d1d1);
            draw.AddQuad(a,b,c,d,held?0xffaff0f4:skin.Edge,held?2f:1f);
            void Pip(float x,float y)
            {
                var p=normal+right*x+down*y;
                uint ink=skin.LightPips?0xfffbfbf5:0xff141312;
                uint rim=skin.LightPips?0xff141312:0xfffbfbf5;
                PipDisc(.196f,rim);
                PipDisc(.143f,ink);

                void PipDisc(float radius,uint tint)
                {
                    const int sides=10;
                    var centerPoint=Project(p);
                    var last=Project(p+right*radius);
                    for(int i=1;i<=sides;i++)
                    {
                        float angle=i*MathF.Tau/sides;
                        var next=Project(p+(right*MathF.Cos(angle)+down*MathF.Sin(angle))*radius);
                        draw.AddTriangleFilled(centerPoint,last,next,tint);
                        last=next;
                    }
                }
            }
            if(value%2!=0)Pip(0,0);
            if(value>=2){Pip(-.48f,-.48f);Pip(.48f,.48f);}
            if(value>=4){Pip(-.48f,.48f);Pip(.48f,-.48f);}
            if(value==6){Pip(-.48f,0);Pip(.48f,0);}
        }
    }
}
