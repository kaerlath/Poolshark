using System.Numerics;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private QuipPack quipPacks=QuipPack.All;
    private int quipGoal=7,quipTimerSeconds=0;
    private (string Game,int Round) quipSelectionKey;
    private readonly List<int> quipSelection=[];
    private QuipPhase quipSoundPhase;
    private (string Game,int Round) quipSoundKey;

    private void DrawQuipSetup()
    {
        AccentText("CARD PACKS");
        foreach(var pack in BoardGame.QuipPackCatalog)
        {
            bool selected=quipPacks.HasFlag(pack.Pack);
            ImGui.BeginDisabled(selected&&quipPacks==pack.Pack);
            if(ImGui.Checkbox(pack.Name,ref selected))
                quipPacks=selected?quipPacks|pack.Pack:quipPacks&~pack.Pack;
            ImGui.EndDisabled();
            if(ImGui.IsItemHovered()&&pack.Pack==QuipPack.Improv)
                ImGui.SetTooltip("Cards Against Improvisation by anroots · CC BY-NC-SA 2.0");
            if(ImGui.IsItemHovered()&&pack.Pack==QuipPack.Library)
                ImGui.SetTooltip("Cards Against Librarianship by Emily Lloyd · CC BY-NC 4.0; JSON compilation CC BY-NC-SA 4.0");
        }
        var counts=BoardGame.QuipPackSize(quipPacks);
        ImGui.TextDisabled($"{counts.Prompts} prompts · {counts.Answers} answers");
        ImGui.SliderInt("Points to win",ref quipGoal,3,20);
        if(ImGui.BeginCombo("Round timer",quipTimerSeconds==0?"Untimed":$"{quipTimerSeconds} seconds"))
        {
            foreach(int seconds in new[]{0,30,45,60,90})
                if(ImGui.Selectable(seconds==0?"Untimed":$"{seconds} seconds",seconds==quipTimerSeconds))quipTimerSeconds=seconds;
            ImGui.EndCombo();
        }
    }

    private void DrawQuipCover(float size,float unit)
    {
        var p=ImGui.GetCursorScreenPos();
        var draw=ImGui.GetWindowDrawList();
        var far=p+new Vector2(size);
        draw.AddRectFilledMultiColor(p,far,0xff30213b,0xff59362c,0xff201b30,0xff213a52);
        draw.AddRect(p+new Vector2(5*unit),far-new Vector2(5*unit),Gold,7*unit);
        var center=(p+far)*.5f;
        float card=size*.33f;
        var back=center+new Vector2(-card*.68f,-card*.22f);
        var front=center+new Vector2(card*.13f,card*.05f);
        draw.AddRectFilled(back,back+new Vector2(card,card*1.16f),0xff332636,8*unit);
        draw.AddRect(back,back+new Vector2(card,card*1.16f),Gold,8*unit,ImDrawFlags.None,2*unit);
        draw.AddRectFilled(front,front+new Vector2(card,card*1.16f),0xffe2d5b7,8*unit);
        draw.AddRect(front,front+new Vector2(card,card*1.16f),0xffd3ac67,8*unit,ImDrawFlags.None,2*unit);
        using(fonts.Display?.Push())
        {
            PokerLabel(draw,"CARDS AGAINST",center-new Vector2(0,size*.31f),size*.082f,0xff9edfff);
            PokerLabel(draw,"EORZEA",center-new Vector2(0,size*.19f),size*.115f,0xfff2ddac);
            PokerLabel(draw,"?",back+new Vector2(card*.5f,card*.58f),card*.53f,Gold);
            PokerLabel(draw,"!",front+new Vector2(card*.5f,card*.58f),card*.53f,0xff393349);
            PokerLabel(draw,"3–10 PLAYERS",center+new Vector2(0,size*.43f),size*.064f,0xffead9af);
        }
        ImGui.Dummy(new Vector2(size));
    }

    private void DrawQuips(BoardGameView state,int viewer,bool waiting,bool canAct,float unit,string game,
        Func<int,string> player,Action<BoardMove> act,bool onlineGame)
    {
        if(state.Quips is not {} view)return;
        if(quipSelectionKey!=(game,view.Round))
        {
            quipSelectionKey=(game,view.Round);
            quipSelection.Clear();
        }
        if(view.Hand is {} current)quipSelection.RemoveAll(id=>!current.Any(c=>c.Id==id));
        if(quipSoundKey.Game!=game)
        {quipSoundKey=(game,view.Round);quipSoundPhase=view.Phase;}
        else if(quipSoundKey.Round!=view.Round)
        {
            quipSoundKey=(game,view.Round);quipSoundPhase=view.Phase;
            if(settings.PokerShuffleSound&&settings.PokerDealSound)PlayGameSound("poker-shuffle-and-deal.wav");
            else if(settings.PokerShuffleSound)PlayGameSound("poker-shuffle.wav");
            else if(settings.PokerDealSound)PlayGameSound("poker-deal-hand.wav");
        }
        else if(quipSoundPhase!=view.Phase)
        {
            quipSoundPhase=view.Phase;
            if(settings.PokerDealSound&&view.Phase==QuipPhase.Judge)PlayGameSound("poker-deal-flop.wav");
        }
        DisplayHeading(BoardGame.QuipsTitle);
        AccentText(waiting?"Waiting for players":state.Finished?BoardResultHeading(state,state.CompletedViewer??viewer,player):
            $"Round {view.Round}  •  {player(view.Judge)} judges  •  First to {view.Target}");
        if(view.ActionMs is int ms)
        {
            long elapsed=onlineGame?Math.Max(0,Environment.TickCount64-view.ReceivedAt):0;
            int seconds=(int)Math.Ceiling(Math.Max(0,ms-elapsed)/1000d);
            DrawTableClock("ROUND TIMER",waiting?null:seconds,!waiting&&!state.Finished,
                view.Phase==QuipPhase.Submit?"Submit your answers":view.Phase==QuipPhase.Judge?"Judge chooses":"Round results",ImGui.GetContentRegionAvail().X,unit);
        }
        int columns=Math.Clamp((int)(ImGui.GetContentRegionAvail().X/(170*unit)),1,5);
        if(ImGui.BeginTable("##quip-roster",columns,ImGuiTableFlags.SizingStretchSame))
        {
            for(int i=0;i<state.SeatCount;i++)
            {
                ImGui.TableNextColumn();
                ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg,i==view.Judge?0xff423543:0xff2e3035);
                ImGui.TextWrapped($"{player(i)}  ·  {state.Totals[i]}");
                ImGui.TextDisabled(state.Conceded[i]?"Conceded":i==view.Judge?"JUDGE":
                    view.Submitted[i]?"Submitted":"Choosing");
            }
            ImGui.EndTable();
        }
        ImGui.Spacing();
        ImGui.PushStyleColor(ImGuiCol.ChildBg,0xff2b253b);
        ImGui.PushStyleColor(ImGuiCol.Border,Gold);
        if(ImGui.BeginChild("##quip-prompt",new(0,Math.Max(108*unit,ImGui.GetTextLineHeight()*4+20*unit)),true))
        {
            AccentText($"PROMPT  •  PICK {view.Prompt.Pick}");
            using(fonts.Display?.Push())ImGui.TextWrapped(view.Prompt.Text);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(2);

        if(ImGui.BeginChild("##quip-table",Vector2.Zero,false))
        {
            if(view.Phase==QuipPhase.Submit)
            {
                int count=view.Submitted.Count(s=>s);
                ImGui.TextWrapped($"{count} of {Enumerable.Range(0,state.SeatCount).Count(i=>i!=view.Judge&&!state.Conceded[i])} answers submitted.");
                if(viewer<0)ImGui.TextDisabled("Spectating · Answers and hands are private until revealed.");
                else if(viewer==view.Judge)ImGui.TextWrapped("You are the judge. Wait for everyone's answers.");
                else if(view.Submitted[viewer])ImGui.TextWrapped("Your answer is in. Waiting for the others.");
                else if(view.Hand is { } hand)
                {
                    AccentText($"YOUR HAND  •  {quipSelection.Count}/{view.Prompt.Pick} selected");
                    ImGui.BeginDisabled(!canAct||quipSelection.Count!=view.Prompt.Pick);
                    if(CyanButton("Submit answer",new(183*unit,34*unit)))
                        act(new("quip-submit",view.Round,Choices:quipSelection.ToArray()));
                    ImGui.EndDisabled();
                    int cardColumns=Math.Clamp((int)(ImGui.GetContentRegionAvail().X/(185*unit)),1,5);
                    if(ImGui.BeginTable("##quip-hand",cardColumns,ImGuiTableFlags.SizingStretchSame))
                    {
                        foreach(var card in hand)
                        {
                            ImGui.TableNextColumn();
                            int selected=quipSelection.IndexOf(card.Id);
                            bool enabled=canAct&&(selected>=0||quipSelection.Count<view.Prompt.Pick);
                            if(DrawQuipCard($"hand-{card.Id}",card.Text,selected>=0?$"Selected {selected+1}":"Select",enabled,selected>=0,unit,135*unit))
                            {
                                if(selected>=0)quipSelection.RemoveAt(selected);else quipSelection.Add(card.Id);
                            }
                        }
                        ImGui.EndTable();
                    }
                }
            }
            else
            {
                bool reveal=view.Phase==QuipPhase.Reveal;
                AccentText(reveal?(view.Winner is int winner?$"{player(winner)} wins the round":"Round finished"):"ANONYMOUS ANSWERS");
                if(!reveal&&viewer!=view.Judge)ImGui.TextDisabled("The judge is choosing their favorite.");
                if(reveal&&!state.Finished)
                {
                    ImGui.BeginDisabled(!canAct||viewer!=view.Judge);
                    if(CyanButton("Next round",new(160*unit,32*unit)))act(new("quip-next"));
                    ImGui.EndDisabled();
                }
                int cardColumns=Math.Clamp((int)(ImGui.GetContentRegionAvail().X/(200*unit)),1,4);
                if(ImGui.BeginTable("##quip-answers",cardColumns,ImGuiTableFlags.SizingStretchSame))
                {
                    foreach(var entry in view.Entries)
                    {
                        ImGui.TableNextColumn();
                        bool won=reveal&&entry.Seat==view.Winner;
                        string title=reveal&&entry.Seat is int seat?player(seat):$"Answer {entry.Id+1}";
                        ImGui.TextWrapped(won?$"WINNER · {title}":title);
                        int slot=0;
                        string text=Regex.Replace(view.Prompt.Text,"_+",_=>slot<entry.Answers.Length?entry.Answers[slot++]:"____");
                        if(slot<entry.Answers.Length)text+="\n\n"+string.Join("\n",entry.Answers.Skip(slot));
                        if(DrawQuipCard($"entry-{entry.Id}",text,"Award point",!reveal&&canAct&&viewer==view.Judge,won,unit,174*unit))
                            act(new("quip-judge",entry.Id));
                    }
                    ImGui.EndTable();
                }
            }
        }
        ImGui.EndChild();
    }

    private bool DrawQuipCard(string id,string text,string label,bool enabled,bool selected,float unit,float height)
    {
        ImGui.PushID(id);
        ImGui.PushStyleColor(ImGuiCol.ChildBg,selected?0xffa9d9db:0xffeee5d6);
        ImGui.PushStyleColor(ImGuiCol.Border,selected?0xff7de7ff:0xffb6aa96);
        ImGui.PushStyleColor(ImGuiCol.Text,0xff252335);
        if(ImGui.BeginChild("##card",new(0,height),true))ImGui.TextWrapped(text);
        ImGui.EndChild();
        ImGui.PopStyleColor(3);
        ImGui.BeginDisabled(!enabled);
        bool clicked=ImGui.Button(label,new(ImGui.GetContentRegionAvail().X,30*unit));
        ImGui.EndDisabled();
        ImGui.PopID();
        return clicked;
    }
}