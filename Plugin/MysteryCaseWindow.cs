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

    private void DrawMystery(BoardGameView state,int viewer,bool canAct,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        if(state.Mystery is not { } mystery)return;
        AccentText("THE MISSING FOLIO");
        if(mystery.Solution is { } solved)ImGui.TextWrapped($"Solution · {DescribeTheory(solved)}");
        if(mystery.Pending is { } pending)ImGui.TextWrapped($"Inquiry · {DescribeTheory(pending)}");
        if(ImGui.BeginChild("##midnight-case",new(0,0),true))
        {
            if(!state.Finished)
            {
                if(canAct)DrawCaseActions(mystery,state.Turn,unit,act);
                else if(mystery.Stage==CaseStage.Refute)ImGui.TextDisabled("Waiting for the evidence response.");
            }
            ImGui.Spacing();
            DrawCaseMap(mystery,state,canAct,unit,player,act);
            if(mystery.Hand is { } hand)
            {
                ImGui.Separator();
                AccentText("PRIVATE EVIDENCE");
                ImGui.TextWrapped(string.Join(" · ",hand.Select(BoardGame.EvidenceName)));
                foreach(var reveal in mystery.Disclosures??[])
                    ImGui.TextWrapped($"{player(reveal.Seat)} showed you {BoardGame.EvidenceName(reveal.Card)}");
                if(ImGui.CollapsingHeader("Detective notebook"))
                {
                    string game=onlineMode&&!boardMode?room:$"local:{boardLocalSequence}";
                    var key=(game,viewer);
                    if(!caseNotebooks.TryGetValue(key,out var notes))caseNotebooks[key]=notes=[];
                    var seen=hand.Concat((mystery.Disclosures??[]).Select(d=>d.Card)).ToHashSet();
                    var lists=new[]{BoardGame.CaseSuspects,BoardGame.CaseItems,BoardGame.CaseLocations};
                    for(int category=0;category<lists.Length;category++)
                    {
                        ImGui.PushID(category);
                        AccentText(category==0?"SUSPECTS":category==1?"ITEMS":"LOCATIONS");
                        for(int i=0;i<lists[category].Count;i++)
                        {
                            var card=new CaseEvidence(category,i);
                            bool ruledOut=seen.Contains(card)||notes.Contains(card);
                            ImGui.BeginDisabled(seen.Contains(card));
                            if(ImGui.Checkbox(lists[category][i],ref ruledOut))
                            {if(ruledOut)notes.Add(card);else notes.Remove(card);}
                            ImGui.EndDisabled();
                        }
                        ImGui.PopID();
                    }
                }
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
        ImGui.EndChild();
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
                if(ImGui.Button("Roll for movement"))act(new("roll"));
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
            else ImGui.TextDisabled($"Rolled {mystery.Roll} · Select a highlighted road square or destination");
        }
        if(mystery.Stage==CaseStage.Inquiry)
        {
            PickCaseValue("Suspect##inquire",BoardGame.CaseSuspects,ref caseSuspect,unit);
            PickCaseValue("Item##inquire",BoardGame.CaseItems,ref caseItem,unit);
            if(CyanButton("Make inquiry"))
                act(new("inquire",Theory:new(caseSuspect,caseItem,mystery.Locations[turn])));
        }
        if(mystery.Stage==CaseStage.Verdict&&ImGui.Button("Pass turn"))act(new("pass"));
        if(ImGui.SmallButton("Make accusation"))ImGui.OpenPopup("Accuse##case");
        if(ImGui.BeginPopup("Accuse##case"))
        {
            ImGui.TextUnformatted("An incorrect accusation ends your investigating turns.");
            PickCaseValue("Suspect##accuse",BoardGame.CaseSuspects,ref caseSuspect,unit);
            PickCaseValue("Item##accuse",BoardGame.CaseItems,ref caseItem,unit);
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

    private static void DrawCaseMap(MysteryView mystery,BoardGameView state,bool canAct,float unit,Func<int,string> player,Action<BoardMove> act)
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
        draw.AddRectFilled(origin,origin+size,0xff302820,5*unit);
        draw.AddRect(origin,origin+size,0xff806854,5*unit);
        var reachable=canAct?mystery.Destinations.ToHashSet():[];
        int target=-1;
        for(int y=1;y<=CaseBoard.Height;y++)
        for(int x=1;x<=CaseBoard.Width;x++)
        {
            if(!CaseBoard.IsRoad(x,y))continue;
            var p=At(x,y);
            int road=CaseBoard.Road(x,y);
            bool legal=reachable.Contains(road);
            draw.AddRectFilled(p+new Vector2(.5f),p+new Vector2(tile-.5f),legal?0xff6f7550:0xff779eb9);
            if(pointer.X>=x-1&&pointer.X<x&&pointer.Y>=y-1&&pointer.Y<y)target=road;
        }
        uint[] colors=[0xff826745,0xff795546,0xff505177,0xff526848,0xff735961,0xff506d47,0xff815f40,0xff426080,0xff635282];
        for(int i=0;i<CaseBoard.RoomCount;i++)
        {
            var (x,y)=CaseBoard.Origin(i);
            var p=At(x,y);
            var end=p+new Vector2(5,4)*tile;
            draw.AddRectFilled(p+new Vector2(1),end-new Vector2(1),colors[i],5*unit);
            draw.AddRect(p+new Vector2(1),end-new Vector2(1),reachable.Contains(i)?CircuitCyan:0xff9c856b,5*unit);
            draw.PushClipRect(p,end,true);
            float font=Math.Min(ImGui.GetFontSize(),tile*.78f);
            PokerLabel(draw,CaseBoard.Names[i],p+new Vector2(2.5f,1.25f)*tile,font,0xffefe2ca);
            if(CaseBoard.Shortcut(i) is int other)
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
            draw.AddRectFilled(center-half*tile,center+half*tile,0xff9cdbfd,1);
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
            draw.AddCircleFilled(center,tile*.21f,tokens[seat]);
            draw.AddCircle(center,tile*.21f,0xff201a18);
            PokerLabel(draw,(seat+1).ToString(),center,Math.Min(ImGui.GetFontSize(),tile*.32f),0xff201a18);
        }
        if(ImGui.IsItemHovered()&&target>=0)
        {
            var occupants=Enumerable.Range(0,state.SeatCount).Where(seat=>mystery.Locations[seat]==target).Select(player);
            string names=string.Join(", ",occupants);
            if(reachable.Contains(target))
            {
                int steps=CaseBoard.Reachable(mystery.Locations[mystery.Actor],mystery.Roll)[target];
                string place=CaseBoard.IsRoom(target)?CaseBoard.Names[target]:"Road square";
                ImGui.SetTooltip($"{place} · {steps} {(steps==1?"move":"moves")}{(names.Length>0?$" · {names}":"")}");
            }
            else if(names.Length>0)ImGui.SetTooltip(names);
        }
        if(clicked&&reachable.Contains(target))act(new("move",target));
    }
}
