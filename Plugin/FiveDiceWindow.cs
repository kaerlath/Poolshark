using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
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
            uint seed=state.DiceRoll?.Seed??(uint)Random.Shared.NextInt64(0,1L<<32);
            int rollingCount=Enumerable.Range(0,5).Count(i=>(state.DiceHeld&(1<<i))==0);
            int index=0;
            for(int i=0;i<5;i++)
                if((state.DiceHeld&(1<<i))==0)diceMotions[i]=DiceMotion.For(seed,index++,rollingCount,DiceRollDuration);
            if(newRoll)
            {
                boardHeld=state.DiceHeld;
                PlayDiceRollSound(rollingCount);
            }
        }
        bool rolling=now<diceAnimationEnd;
        float trayHeight=152*unit;
        DisplayHeading("Five Dice");
        DrawFiveDiceStatus(state,viewer,waiting,rolling,unit,player);
        DrawFiveDiceScorecard(state,viewer,canAct,rolling,unit,player,act);
        ImGui.Spacing();
        AccentText("DICE TRAY");
        var appearance=CurrentDiceAppearance(state.DiceRoll);
        var origin=ImGui.GetCursorScreenPos();
        float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
        var draw=ImGui.GetWindowDrawList();
        DrawDiceTraySurface(draw,origin,new Vector2(width,trayHeight),unit,appearance.Felt);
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
            DrawTrayDie(draw,center+offset,size,faces[i],rotation,held&&!animated,appearance.Skin,appearance.Texture,appearance.Pips,appearance.Effect,
                !held&&diceAnimationEnd>0?now-diceAnimationEnd:-1,unchecked((state.DiceRoll?.Seed??(uint)diceAnimationEnd)+(uint)i));
            if(held&&!animated)
                PokerLabel(draw,"HELD",center+new Vector2(0,size*.61f),Math.Min(13*unit,size*.2f),appearance.Felt.Text);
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
        float height=Math.Min(20*(ImGui.GetTextLineHeight()+2*ImGui.GetStyle().CellPadding.Y)+2*ImGui.GetStyle().WindowPadding.Y+4*unit,Math.Max(130*unit,ImGui.GetContentRegionAvail().Y-213*unit));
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
                var sections=state.Cards!.Select(BoardGame.DiceBreakdown).ToArray();
                void Summary(string label,Func<(int Upper,int Bonus,int Lower),int> value,bool bonus=false)
                {
                    ImGui.TableNextRow();
                    ImGui.TableSetBgColor(ImGuiTableBgTarget.RowBg0,0xff34271b);
                    ImGui.TableNextColumn();
                    AccentText(label);
                    for(int seat=0;seat<state.SeatCount;seat++){
                        ImGui.TableNextColumn();
                        int points=value(sections[seat]);
                        if(bonus&&points>0)ImGui.TextColored(ImGui.ColorConvertU32ToFloat4(Gold),$"+{points}");
                        else ImGui.TextUnformatted(points.ToString());
                    }
                }
                for(int row=0;row<BoardGame.DiceCategories.Count;row++)
                {
                    if(row==6){
                        Summary("Upper subtotal",s=>s.Upper);
                        Summary("Bonus (+35 at 63)",s=>s.Bonus,true);
                    }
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
                Summary("Lower subtotal",s=>s.Lower);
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

}
