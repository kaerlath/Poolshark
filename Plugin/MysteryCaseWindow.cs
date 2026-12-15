using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private int caseSuspect,caseItem,caseLocation;
    private readonly Dictionary<(string Game,int Viewer),HashSet<CaseEvidence>> caseNotebooks=[];

    private static string DescribeTheory(CaseTheory theory)
        => $"{BoardGame.CaseSuspects[theory.Suspect]} · {BoardGame.CaseItems[theory.Item]} · {BoardGame.CaseLocations[theory.Location]}";

    private const int CaseRollDuration=930;
    private (string Game,int Investigator,int Roll) caseRollState;
    private long caseRollStarted;
    private DiceMotion caseRollMotion;

    private void DrawMystery(BoardGameView state,int viewer,bool waiting,bool canAct,float unit,string game,
        Func<int,string> player,Action<BoardMove> act)
    {
        if(state.Mystery is not { } mystery)return;
        long now=Environment.TickCount64;
        var rollKey=(game,state.Turn,mystery.Roll);
        if(caseRollState!=rollKey)
        {
            caseRollStarted=caseRollState.Game==game&&mystery.Roll>0&&mystery.Stage==CaseStage.Move?now:0;
            caseRollState=rollKey;
            caseRollMotion=DiceMotion.For((uint)Random.Shared.NextInt64(0,1L<<32),0,1,CaseRollDuration);
        }
        bool rolling=caseRollStarted!=0&&now-caseRollStarted<CaseRollDuration;
        DisplayHeading(BoardGame.MysteryTitle);
        string turn=state.Finished
            ?state.Winners.Length==0?"Case unsolved":state.Winners[0]==viewer?"You solved the case":$"{player(state.Winners[0])} solved the case"
            :waiting?"Waiting for players":mystery.Actor==viewer?"Your turn":$"{player(mystery.Actor)} to play";
        string status=rolling?"Rolling for movement":mystery.Stage switch
        {
            CaseStage.Move when mystery.Roll>0=>$"{mystery.Roll} {(mystery.Roll==1?"move":"moves")} available",
            CaseStage.Move=>"Roll for movement",
            CaseStage.Inquiry=>"Make an inquiry",
            CaseStage.Refute=>"Waiting for evidence",
            CaseStage.Verdict=>"Accuse or pass",
            _=>"Investigation complete"
        };
        ImGui.PushStyleColor(ImGuiCol.ChildBg,state.Finished?0xff212d39:0xff3e321b);
        ImGui.PushStyleColor(ImGuiCol.Border,state.Finished?0xffa4dcff:CircuitCyan);
        if(ImGui.BeginChild("##case-status",new(0,ImGui.GetTextLineHeight()+13*unit),true))
        {
            using(fonts.Display?.Push())ImGui.TextColored(state.Finished?0xffa4dcff:CircuitCyan,turn);
            ImGui.SameLine();
            ImGui.TextUnformatted($"·  {status}");
        }
        ImGui.EndChild();
        ImGui.PopStyleColor(2);
        if(mystery.Solution is { } solved)ImGui.TextWrapped($"Solution · {DescribeTheory(solved)}");
        if(mystery.Pending is { } pending)ImGui.TextWrapped($"Inquiry · {DescribeTheory(pending)}");
        if(ImGui.BeginChild("##midnight-case",Vector2.Zero,false))
        {
            bool wide=ImGui.GetContentRegionAvail().X>=900*unit;
            if(wide)
            {
                if(ImGui.BeginTable("##case-columns",2,ImGuiTableFlags.SizingStretchProp))
                {
                    ImGui.TableSetupColumn("Travel board",ImGuiTableColumnFlags.WidthStretch,1.12f);
                    ImGui.TableSetupColumn("Evidence",ImGuiTableColumnFlags.WidthStretch,1);
                    ImGui.TableNextColumn();
                    DrawCaseTravel(state,viewer,canAct,rolling,now,unit,player,act);
                    ImGui.TableNextColumn();
                    DrawCaseCast(state,viewer,player);
                    DrawCaseEvidence(mystery,viewer,game,unit,player);
                    ImGui.EndTable();
                }
            }
            else
            {
                DrawCaseTravel(state,viewer,canAct,rolling,now,unit,player,act);
                DrawCaseCast(state,viewer,player);
                DrawCaseEvidence(mystery,viewer,game,unit,player);
            }
        }
        ImGui.EndChild();
    }

    private void DrawCaseTravel(BoardGameView state,int viewer,bool canAct,bool rolling,long now,float unit,
        Func<int,string> player,Action<BoardMove> act)
    {
        var mystery=state.Mystery!;
        AccentText("TRAVEL BOARD");
        ImGui.SameLine();
        ImGui.TextDisabled("Gold tabs mark entrances");
        DrawCaseMap(mystery,state,viewer,canAct&&!rolling,unit,player,act);
        var p=ImGui.GetCursorScreenPos();
        float width=ImGui.GetContentRegionAvail().X;
        float height=90*unit;
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(p,p+new Vector2(width,height),0xff321f42,7*unit);
        draw.AddRect(p,p+new Vector2(width,height),0xff635884,7*unit);
        for(int i=0;i<75;i++)
        {
            var grain=p+new Vector2(5*unit+(width-10*unit)*((i*59)%79)/79f,
                5*unit+(height-10*unit)*((i*31)%83)/83f);
            draw.AddCircleFilled(grain,.65f*unit,0x22ffffff,5);
        }
        var center=p+new Vector2(47*unit,height*.46f);
        float faceSize=45*unit;
        float progress=rolling?caseRollMotion.Progress(now-caseRollStarted):1;
        var offset=rolling?caseRollMotion.Offset(progress,new(62*unit,66*unit)):Vector2.Zero;
        var rotation=rolling?caseRollMotion.Rotation(progress,Quaternion.Identity):Quaternion.Identity;
        draw.AddCircleFilled(center+new Vector2(offset.X,5*unit),faceSize*.45f,0x500a0810);
        DrawTrayDie(draw,center+offset,faceSize,Math.Max(1,mystery.Roll),rotation,false,TraySkins[^1],null);
        ImGui.SetCursorScreenPos(p+new Vector2(95*unit,11*unit));
        ImGui.BeginDisabled(!canAct||rolling||mystery.Roll>0||mystery.Stage!=CaseStage.Move);
        if(CyanButton("Roll for movement"))act(new("roll"));
        ImGui.EndDisabled();
        ImGui.SetCursorScreenPos(p+new Vector2(95*unit,44*unit));
        ImGui.TextWrapped(rolling?"Rolling…":mystery.Roll>0
            ?$"Rolled {mystery.Roll} · Select a highlighted square or destination."
            :"Roll to see which spaces you can reach.");
        ImGui.SetCursorScreenPos(p+new Vector2(0,height+7*unit));
        ImGui.Dummy(Vector2.Zero);
        if(!state.Finished&&canAct&&!rolling)DrawCaseActions(mystery,state.Turn,unit,act);
    }

    private static void DrawCaseCast(BoardGameView state,int viewer,Func<int,string> player)
    {
        AccentText("CAST");
        if(ImGui.BeginTable("##case-cast",2,ImGuiTableFlags.RowBg|ImGuiTableFlags.SizingStretchProp))
        {
            ImGui.TableSetupColumn("Suspect",ImGuiTableColumnFlags.WidthStretch,1);
            ImGui.TableSetupColumn("Played by",ImGuiTableColumnFlags.WidthStretch,1.25f);
            ImGui.TableHeadersRow();
            for(int suspect=0;suspect<BoardGame.CaseSuspects.Count;suspect++)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if(suspect==viewer)ImGui.TextColored(CircuitCyan,BoardGame.CaseSuspects[suspect]);
                else ImGui.TextWrapped(BoardGame.CaseSuspects[suspect]);
                ImGui.TableNextColumn();
                if(suspect>=state.SeatCount)ImGui.TextDisabled("Unassigned");
                else if(state.Conceded[suspect])ImGui.TextWrapped($"{player(suspect)} · Conceded");
                else if(suspect==viewer)ImGui.TextColored(CircuitCyan,"You");
                else ImGui.TextWrapped(player(suspect));
            }
            ImGui.EndTable();
        }
        ImGui.Spacing();
    }

    private void DrawCaseEvidence(MysteryView mystery,int viewer,string game,float unit,Func<int,string> player)
    {
        if(mystery.Hand is { } hand)
        {
            AccentText("PRIVATE EVIDENCE");
            ImGui.SameLine();
            ImGui.TextDisabled("Visible only to you");
            ImGui.TextWrapped("Cards in your hand are marked. Check off other clues as you rule them out.");
            var key=(game,viewer);
            if(!caseNotebooks.TryGetValue(key,out var notes))caseNotebooks[key]=notes=[];
            var lists=new[]{BoardGame.CaseSuspects,BoardGame.CaseItems,BoardGame.CaseLocations};
            string[] headings=["SUSPECTS","WEAPONS","LOCATIONS"];
            ImGui.PushStyleColor(ImGuiCol.TableBorderLight,0xff584b38);
            if(ImGui.BeginTable("##case-evidence",3,ImGuiTableFlags.BordersInnerV|ImGuiTableFlags.SizingStretchSame))
            {
                for(int category=0;category<lists.Length;category++)ImGui.TableSetupColumn(headings[category]);
                ImGui.TableHeadersRow();
                for(int index=0;index<lists.Max(list=>list.Count);index++)
                {
                    ImGui.TableNextRow();
                    for(int category=0;category<lists.Length;category++)
                    {
                        ImGui.TableNextColumn();
                        if(index>=lists[category].Count)continue;
                        ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg,0xff291e12);
                        var card=new CaseEvidence(category,index);
                        bool inHand=hand.Contains(card);
                        var reveal=mystery.Disclosures?.FirstOrDefault(d=>d.Card==card);
                        bool known=inHand||reveal is not null;
                        bool checkedOff=known||notes.Contains(card);
                        ImGui.BeginDisabled(known);
                        if(ImGui.Checkbox($"##case-note-{category}-{index}",ref checkedOff))
                        {if(checkedOff)notes.Add(card);else notes.Remove(card);}
                        ImGui.EndDisabled();
                        ImGui.SameLine();
                        ImGui.BeginGroup();
                        if(known)ImGui.PushStyleColor(ImGuiCol.Text,0xffe9ebad);
                        ImGui.TextWrapped(lists[category][index]);
                        if(known)
                        {
                            ImGui.PopStyleColor();
                            ImGui.TextWrapped(inHand?"In hand":$"Shown by {player(reveal!.Seat)}");
                        }
                        ImGui.EndGroup();
                    }
                }
                ImGui.EndTable();
            }
            ImGui.PopStyleColor();
        }
        if(ImGui.CollapsingHeader("Investigation log"))
        {
            if(mystery.Log.Length==0)ImGui.TextDisabled("No inquiries yet.");
            foreach(var entry in mystery.Log.Reverse())
            {
                string answer=entry.Accusation?"Accusation":entry.RefutedBy is int seat?$"Disproved by {player(seat)}":"Unanswered";
                ImGui.TextWrapped($"{player(entry.Investigator)} · {DescribeTheory(entry.Theory)} · {answer}");
            }
        }
    }

    private void DrawCaseActions(MysteryView mystery,int turn,float unit,Action<BoardMove> act)
    {
        if(mystery.Stage==CaseStage.Refute)
        {
            AccentText("SHOW ONE CARD PRIVATELY");
            foreach(var evidence in mystery.ReplyOptions??[])
                if(ImGui.Button(BoardGame.EvidenceName(evidence)))act(new("refute",Evidence:evidence));
            return;
        }
        if(mystery.Stage==CaseStage.Move)
        {
            if(mystery.Roll==0)
            {

                if(mystery.Shortcut is int shortcut)
                {
                    ImGui.SameLine();
                    if(ImGui.Button($"Passage to {BoardGame.CaseLocations[shortcut]}"))act(new("shortcut",shortcut));
                }
                if(mystery.CanStay)
                {
                    ImGui.SameLine();
                    if(ImGui.Button("Inquire here"))act(new("stay"));
                }
            }

        }
        if(mystery.Stage==CaseStage.Inquiry)
        {
            PickCaseValue("Suspect##inquire",BoardGame.CaseSuspects,ref caseSuspect,unit);
            PickCaseValue("Weapon##inquire",BoardGame.CaseItems,ref caseItem,unit);
            if(CyanButton("Make inquiry"))
                act(new("inquire",Theory:new(caseSuspect,caseItem,mystery.Locations[turn])));
        }
        if(mystery.Stage==CaseStage.Verdict&&ImGui.Button("Pass turn"))act(new("pass"));
        if(ImGui.SmallButton("Make accusation"))ImGui.OpenPopup("Accuse##case");
        if(ImGui.BeginPopup("Accuse##case"))
        {
            ImGui.TextUnformatted("An incorrect accusation ends your investigating turns.");
            PickCaseValue("Suspect##accuse",BoardGame.CaseSuspects,ref caseSuspect,unit);
            PickCaseValue("Weapon##accuse",BoardGame.CaseItems,ref caseItem,unit);
            PickCaseValue("Location##accuse",BoardGame.CaseLocations,ref caseLocation,unit);
            if(ImGui.Button("Submit accusation"))
            {act(new("accuse",Theory:new(caseSuspect,caseItem,caseLocation)));ImGui.CloseCurrentPopup();}
            ImGui.SameLine();
            if(ImGui.Button("Cancel"))ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
    }

    private static void PickCaseValue(string label,IReadOnlyList<string> options,ref int index,float unit)
    {
        ImGui.SetNextItemWidth(175*unit);
        if(!ImGui.BeginCombo(label,options[index]))return;
        for(int i=0;i<options.Count;i++)
            if(ImGui.Selectable(options[i],index==i))index=i;
        ImGui.EndCombo();
    }

    private static void DrawCaseMap(MysteryView mystery,BoardGameView state,int viewer,bool canAct,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        float width=ImGui.GetContentRegionAvail().X;
        float tile=Math.Max(1,Math.Min(width/CaseBoard.Width,34*unit));
        var size=new Vector2(tile*CaseBoard.Width,tile*CaseBoard.Height);
        var origin=ImGui.GetCursorScreenPos()+new Vector2(Math.Max(0,(width-size.X)/2),0);
        ImGui.SetCursorScreenPos(origin);
        bool clicked=ImGui.InvisibleButton("##case-board",size);
        var pointer=(ImGui.GetMousePos()-origin)/tile;
        Vector2 At(int x,int y)=>origin+new Vector2(x-1,y-1)*tile;
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin,origin+size,0xff3c3026,5*unit);
        draw.AddRect(origin,origin+size,0xff55778c,5*unit);
        var reachable=canAct&&mystery.Stage==CaseStage.Move&&mystery.Roll>0?CaseBoard.Reachable(mystery.Locations[mystery.Actor],mystery.Roll):[];
        int target=-1;
        for(int y=1;y<=CaseBoard.Height;y++)
        for(int x=1;x<=CaseBoard.Width;x++)
        {
            if(!CaseBoard.IsRoad(x,y))continue;
            var p=At(x,y);
            int road=CaseBoard.Road(x,y);
            bool legal=reachable.ContainsKey(road);
            draw.AddRectFilled(p+new Vector2(.5f),p+new Vector2(tile-.5f),legal?0xffece99c:0xff77a2bc);
            if(legal)PokerLabel(draw,reachable[road].ToString(),p+new Vector2(tile*.5f),tile*.48f,0xff352b10);
            if(pointer.X>=x-1&&pointer.X<x&&pointer.Y>=y-1&&pointer.Y<y)target=road;
        }
        uint[] colors=[0xff846b46,0xff77564b,0xff454a87,0xff4c6845,0xff795265,0xff58663c,0xff90703d,0xff3c5b82,0xff5f538c];
        for(int i=0;i<CaseBoard.RoomCount;i++)
        {
            var (x,y)=CaseBoard.Origin(i);
            var p=At(x,y);
            var end=p+new Vector2(5,4)*tile;
            var inner=p+new Vector2(1);
            var outer=end-new Vector2(1);
            const int bands=12;
            for(int band=0;band<bands;band++)
            {
                float top=band/(float)bands,bottom=(band+1f)/bands;
                uint Shade(float amount)=>ImGui.ColorConvertFloat4ToU32(Vector4.Lerp(
                    ImGui.ColorConvertU32ToFloat4(colors[i]),ImGui.ColorConvertU32ToFloat4(0xff443429),amount));
                draw.AddRectFilledMultiColor(new(inner.X,float.Lerp(inner.Y,outer.Y,top)),
                    new(outer.X,float.Lerp(inner.Y,outer.Y,bottom)),Shade(top*.64f),Shade(.36f+top*.64f),
                    Shade(.36f+bottom*.64f),Shade(bottom*.64f));
            }
            draw.AddRect(p+new Vector2(1),end-new Vector2(1),reachable.ContainsKey(i)?CircuitCyan:0xff9c856b,5*unit);
            draw.PushClipRect(p,end,true);
            float font=Math.Min(ImGui.GetFontSize(),tile*.78f);
            PokerLabel(draw,CaseBoard.Names[i],p+new Vector2(2.5f,1.25f)*tile,font,0xffefe2ca);
            if(CaseBoard.Shortcut(i) is not null)
                PokerLabel(draw,i is 0 or 8?"Skyferry A":"Skyferry B",p+new Vector2(2.5f,2.05f)*tile,font*.78f,0xffebcded);
            draw.PopClipRect();
            if(pointer.X>=x-1&&pointer.X<x+4&&pointer.Y>=y-1&&pointer.Y<y+3)target=i;
        }
        foreach(var door in CaseBoard.Doors)
        {
            var center=At(door.X,door.Y)+new Vector2(tile*.5f);
            var normal=new Vector2(door.RoadX-door.X,door.RoadY-door.Y);
            center+=normal*(tile*.46f);
            var half=normal.X==0?new Vector2(.28f,.08f):new Vector2(.08f,.28f);
            draw.AddRectFilled(center-half*tile,center+half*tile,0xff99d9f5,1);
        }
        uint[] tokens=[0xffe6e48c,0xff659def,0xffdfa5db,0xff82ce8d,0xffebce95,0xffece0ca];
        for(int seat=0;seat<state.SeatCount;seat++)
        {
            int node=mystery.Locations[seat];
            int ordinal=mystery.Locations.Take(seat).Count(n=>n==node);
            Vector2 center;
            if(CaseBoard.IsRoom(node))
            {
                var (x,y)=CaseBoard.Origin(node);
                center=At(x,y)+new Vector2(.65f+ordinal*.72f,3.12f)*tile;
            }
            else
            {
                var (x,y)=CaseBoard.Coordinates(node);
                center=At(x,y)+new Vector2(.5f,.5f)*tile;
                if(mystery.Locations.Count(n=>n==node)>1)
                    center=At(x,y)+new Vector2(.25f+.25f*(ordinal%3),.3f+.4f*(ordinal/3))*tile;
            }
            if(seat==viewer)
            {
                var half=new Vector2(tile*.46f,tile*.235f);
                draw.AddRectFilled(center-half,center+half,0xffece99c,tile*.2f);
                PokerLabel(draw,"YOU",center,Math.Min(ImGui.GetFontSize(),tile*.37f),0xff3d3111);
                continue;
            }
            draw.AddCircleFilled(center,tile*.21f,tokens[seat]);
            draw.AddCircle(center,tile*.21f,0xff201a18);
            PokerLabel(draw,(seat+1).ToString(),center,Math.Min(ImGui.GetFontSize(),tile*.32f),0xff201a18);
        }
        if(ImGui.IsItemHovered()&&target>=0)
        {
            var occupants=Enumerable.Range(0,state.SeatCount).Where(seat=>mystery.Locations[seat]==target)
                .Select(seat=>$"{BoardGame.CaseSuspects[seat]} · {(seat==viewer?"You":player(seat))}");
            string names=string.Join(", ",occupants);
            if(reachable.ContainsKey(target))
            {
                int steps=reachable[target];
                string place=CaseBoard.IsRoom(target)?CaseBoard.Names[target]:"Road square";
                ImGui.SetTooltip($"{place} · {steps} {(steps==1?"move":"moves")}{(names.Length>0?$" · {names}":"")}");
            }
            else if(names.Length>0)ImGui.SetTooltip(names);
        }
        if(clicked&&reachable.ContainsKey(target))act(new("move",target));
    }
}
