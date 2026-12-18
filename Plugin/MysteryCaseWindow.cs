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
            var budget=ClassicLayoutBudget(unit);
            bool wide=budget.X>=900*unit;
            float sidebarWidth=Math.Clamp(budget.X*.30f,355*unit,540*unit);
            float padding=ImGui.GetStyle().CellPadding.X;
            float boardWidth=wide?budget.X-sidebarWidth-4*padding:budget.X;
            float tile=Math.Max(1,MathF.Floor(Math.Min((boardWidth-8*unit)/CaseBoard.Width,(budget.Y-8*unit)/CaseBoard.Height)));
            if(wide)
            {
                if(ImGui.BeginTable("##case-columns",2,ImGuiTableFlags.SizingFixedFit,new Vector2(budget.X,0)))
                {
                    ImGui.TableSetupColumn("Travel board",ImGuiTableColumnFlags.WidthFixed,tile*CaseBoard.Width+8*unit);
                    ImGui.TableSetupColumn("Evidence",ImGuiTableColumnFlags.WidthStretch,1);
                    ImGui.TableNextColumn();
                    DrawCaseMap(mystery,state,viewer,canAct&&!rolling,tile,unit,player,act);
                    ImGui.TableNextColumn();
                    DrawCaseTravel(state,canAct,rolling,now,unit,act);
                    DrawCaseCast(state,viewer,unit,player);
                    DrawCaseEvidence(mystery,viewer,game,unit,player);
                    ImGui.EndTable();
                }
            }
            else
            {
                DrawCaseMap(mystery,state,viewer,canAct&&!rolling,tile,unit,player,act);
                DrawCaseTravel(state,canAct,rolling,now,unit,act);
                DrawCaseCast(state,viewer,unit,player);
                DrawCaseEvidence(mystery,viewer,game,unit,player);
            }
        }
        ImGui.EndChild();
    }

    private void DrawCaseTravel(BoardGameView state,bool canAct,bool rolling,long now,float unit,Action<BoardMove> act)
    {
        var mystery=state.Mystery!;
        AccentText("TRAVEL & INVESTIGATION");
        var p=ImGui.GetCursorScreenPos();
        float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
        float height=82*unit;
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(p,p+new Vector2(width,height),0xff321f42,7*unit);
        draw.AddRect(p,p+new Vector2(width,height),0xff635884,7*unit);
        for(int i=0;i<75;i++)
        {
            var grain=p+new Vector2(5*unit+(width-10*unit)*((i*59)%79)/79f,
                5*unit+(height-10*unit)*((i*31)%83)/83f);
            draw.AddCircleFilled(grain,.65f*unit,0x22ffffff,5);
        }
        var center=p+new Vector2(44*unit,height*.47f);
        float faceSize=52*unit;
        float progress=rolling?caseRollMotion.Progress(now-caseRollStarted):1;
        var offset=rolling?caseRollMotion.Offset(progress,new(62*unit,66*unit)):Vector2.Zero;
        var rotation=rolling?caseRollMotion.Rotation(progress,Quaternion.Identity):Quaternion.Identity;
        var skin=TraySkins[Math.Clamp(settings.FiveDiceSkin,0,TraySkins.Length-1)];
        var texture=skin.File is {} file?textures.GetFromFile(Path.Combine(assetDirectory,"DiceSkins",file+".png")).GetWrapOrDefault():null;
        draw.PushClipRect(p,p+new Vector2(width,height),true);
        draw.AddCircleFilled(center+new Vector2(offset.X,5*unit),faceSize*.45f,0x500a0810);
        if(mystery.Roll>0)DrawTrayDie(draw,center+offset,faceSize,mystery.Roll,rotation,false,skin,texture);
        else draw.AddRect(center-new Vector2(faceSize*.5f),center+new Vector2(faceSize*.5f),0xff927689,6*unit);
        draw.PopClipRect();
        ImGui.SetCursorScreenPos(p+new Vector2(84*unit,10*unit));
        using(fonts.Display?.Push())ImGui.TextColored(0xffa4dcff,rolling?"ROLLING…":mystery.Roll>0?$"{mystery.Roll} MOVES":"READY TO ROLL");
        ImGui.SetCursorScreenPos(p+new Vector2(84*unit,36*unit));
        ImGui.TextWrapped(rolling?"Rolling for movement":mystery.Roll>0?"Select a highlighted square or location.":"Roll to reveal reachable spaces.");
        ImGui.SetCursorScreenPos(p+new Vector2(0,height+7*unit));
        ImGui.Dummy(Vector2.Zero);
        ImGui.BeginDisabled(!canAct||rolling||mystery.Roll>0||mystery.Stage!=CaseStage.Move);
        using(fonts.Display?.Push())if(CyanButton("ROLL FOR MOVEMENT",new Vector2(width,40*unit)))act(new("roll"));
        ImGui.EndDisabled();
        ImGui.TextColored(0xffa4d0ec,"■");ImGui.SameLine();ImGui.TextUnformatted("Reachable square");
        ImGui.SameLine();ImGui.TextColored(0xff79b8e4,"▣");ImGui.SameLine();ImGui.TextUnformatted("Entrance");
        ImGui.TextColored(0xffe7d28e,"A / B");ImGui.SameLine();ImGui.TextUnformatted("Matching skyferries");
        ImGui.SameLine();ImGui.TextColored(0xff82d8f3,"YOU");ImGui.SameLine();ImGui.TextUnformatted("Your position");
        if(!state.Finished&&canAct&&!rolling)DrawCaseActions(mystery,state.Turn,unit,act);
        ImGui.Spacing();
    }

    private static readonly uint[] CaseTokenColors=[0xff8cd7f0,0xfff5c478,0xffd3b0ea,0xff9dce82,0xff6996e6,0xfff0b8c7];
    private static void DrawCaseCast(BoardGameView state,int viewer,float unit,Func<int,string> player)
    {
        AccentText("INVESTIGATORS");
        for(int suspect=0;suspect<BoardGame.CaseSuspects.Count;suspect++)
        {
            var p=ImGui.GetCursorScreenPos();float w=Math.Max(1,ImGui.GetContentRegionAvail().X),h=34*unit;
            var d=ImGui.GetWindowDrawList();ImGui.Dummy(new Vector2(w,h));
            bool active=suspect==viewer;
            d.AddRectFilled(p,p+new Vector2(w,h),active?0xff494132:0xff41352b,5*unit);
            d.AddRect(p,p+new Vector2(w,h),active?CircuitCyan:0xff655748,5*unit);
            var icon=p+new Vector2(17*unit,h*.5f);d.AddCircleFilled(icon,11*unit,CaseTokenColors[suspect]);
            PokerLabel(d,(suspect+1).ToString(),icon,13*unit,0xff2b2420);
            string name=BoardGame.CaseSuspects[suspect];
            string role=suspect>=state.SeatCount?"Unassigned":state.Conceded[suspect]?$"{player(suspect)} · Conceded":active?"YOU":player(suspect);
            float roleWidth=ImGui.CalcTextSize(role).X;
            d.PushClipRect(p+new Vector2(34*unit,0),p+new Vector2(Math.Max(34*unit,w-12*unit),h),true);
            d.AddText(p+new Vector2(34*unit,(h-ImGui.GetTextLineHeight())*.5f),0xffece6db,name);
            float roleX=Math.Max(34*unit+ImGui.CalcTextSize(name).X+8*unit,w-roleWidth-10*unit);
            d.AddText(p+new Vector2(roleX,(h-ImGui.GetTextLineHeight())*.5f),active?CaseTokenColors[suspect]:0xffbeb6ae,role);
            d.PopClipRect();
            if(ImGui.IsItemHovered())ImGui.SetTooltip($"{name} · {role}");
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
                        ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg,index%2==0?0xff342b22u:0xff413529u);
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
        if(ImGui.CollapsingHeader("Investigation log",ImGuiTreeNodeFlags.DefaultOpen))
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

    private void DrawCaseMap(MysteryView mystery,BoardGameView state,int viewer,bool canAct,float tile,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        var size=new Vector2(tile*CaseBoard.Width,tile*CaseBoard.Height);
        var origin=ImGui.GetCursorScreenPos()+new Vector2(4*unit);
        bool clicked=ImGui.InvisibleButton("##case-board",size+new Vector2(8*unit));
        var pointer=(ImGui.GetMousePos()-origin)/tile;
        Vector2 At(int x,int y)=>origin+new Vector2(x-1,y-1)*tile;
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin-new Vector2(4*unit),origin+size+new Vector2(4*unit),0xff7192ad,6*unit);
        draw.AddRectFilledMultiColor(origin,origin+size,0xff4a3925,0xff34281c,0xff463b34,0xff34281c);
        draw.AddRect(origin,origin+size,0xff9ab5d2,5*unit,ImDrawFlags.None,1.5f*unit);
        void Ornament(Vector2 center,float radius,bool compass)
        {
            uint ink=0x657391ad;draw.AddCircle(center,radius,ink,32);draw.AddCircle(center,radius*.82f,ink,32);
            int points=compass?8:4;
            for(int i=0;i<points;i++)
            {
                float angle=i*MathF.Tau/points;var direction=new Vector2(MathF.Cos(angle),MathF.Sin(angle));var side=new Vector2(-direction.Y,direction.X);
                var tip=center+direction*radius*.74f;
                draw.AddTriangleFilled(tip,center+side*radius*.14f,center-side*radius*.14f,0x407399ad);
                draw.AddTriangle(tip,center+side*radius*.14f,center-side*radius*.14f,ink);
            }
        }
        Ornament(origin+new Vector2(6.5f,2)*tile,tile, true);
        Ornament(origin+new Vector2(14.5f,2)*tile,tile,false);
        Ornament(origin+new Vector2(2.5f,18)*tile,tile*.58f,false);
        Ornament(origin+new Vector2(18.5f,18)*tile,tile*.58f,true);
        var reachable=canAct&&mystery.Stage==CaseStage.Move&&mystery.Roll>0?CaseBoard.Reachable(mystery.Locations[mystery.Actor],mystery.Roll):[];
        int target=-1;
        for(int y=1;y<=CaseBoard.Height;y++)
        for(int x=1;x<=CaseBoard.Width;x++)
        {
            if(!CaseBoard.IsRoad(x,y))continue;
            var p=At(x,y);
            int road=CaseBoard.Road(x,y);
            bool legal=reachable.ContainsKey(road);
            var a=p+new Vector2(.6f);var b=p+new Vector2(tile-.6f);
            uint shade=legal?0xff83cbea:(x+y)%2==0?0xffa0adae:0xffabb9b7;
            draw.AddRectFilled(a,b,shade,2*unit);
            draw.AddRect(a,b,legal?0xffa3e5fc:0xff82958e,2*unit,ImDrawFlags.None,legal?1.5f*unit:.7f*unit);
            draw.AddLine(p+new Vector2(tile*.08f,tile*.66f),p+new Vector2(tile*.42f,tile*.66f),legal?0x80638aa8:0x707e898e,unit);
            draw.AddLine(p+new Vector2(tile*.65f,tile*.07f),p+new Vector2(tile*.65f,tile*.20f),legal?0x80638aa8:0x707e898e,unit);
            if(legal)PokerLabel(draw,reachable[road].ToString(),p+new Vector2(tile*.5f),tile*.48f,0xff243c52);
            if(pointer.X>=x-1&&pointer.X<x&&pointer.Y>=y-1&&pointer.Y<y)target=road;
        }
        uint[] colors=[0xfff0e0bc,0xfff0d9b8,0xffa0b7f3,0xffa3d7b4,0xfff3b3cd,0xffc0e2b6,0xfff5d8ae,0xff96ccf3,0xffe0b4ef];
        var atlas=ClassicArt("case-locations");
        for(int i=0;i<CaseBoard.RoomCount;i++)
        {
            var (x,y)=CaseBoard.Origin(i);
            var p=At(x,y);
            var end=p+new Vector2(5,4)*tile;
            draw.AddRectFilled(p+new Vector2(1),end-new Vector2(1),0xff43352b,4*unit);
            if(atlas is not null)
            {
                // Each illustration occupies one exact third of the generated atlas.
                // Room rectangles and hit tests still come exclusively from CaseBoard.
                var uv0=new Vector2(i%3/3f,i/3/3f)+new Vector2(.001f);
                var uv1=new Vector2((i%3+1)/3f,(i/3+1)/3f)-new Vector2(.001f);
                draw.AddImage(atlas.Handle,p+new Vector2(2*unit),end-new Vector2(2*unit),uv0,uv1);
                draw.AddRectFilledMultiColor(p+new Vector2(2*unit),p+new Vector2(5,1.4f)*tile,0xb01b1308,0xb01b1308,0x001b1308,0x001b1308);
                draw.AddRectFilledMultiColor(p+new Vector2(0,2.7f)*tile,end,0x001b1308,0x001b1308,0xb01b1308,0xb01b1308);
            }
            bool legal=reachable.ContainsKey(i);
            draw.AddRect(p+new Vector2(1),end-new Vector2(1),legal?0xffa3e5fc:0xff8ca5b4,4*unit,ImDrawFlags.None,legal?3*unit:1.2f*unit);
            draw.PushClipRect(p,end,true);
            var nameMin=p+new Vector2(.18f,.16f)*tile;var nameMax=p+new Vector2(4.82f,.84f)*tile;
            draw.AddRectFilled(nameMin,nameMax,0xeb302418,4*unit);draw.AddRect(nameMin,nameMax,colors[i],4*unit);
            using(fonts.Display?.Push())
            {
                float font=Math.Min(tile*.44f,ImGui.GetFontSize()*4.35f*tile/Math.Max(1,ImGui.CalcTextSize(CaseBoard.Names[i]).X));
                PokerLabel(draw,CaseBoard.Names[i],(nameMin+nameMax)*.5f,font,colors[i]);
                if(CaseBoard.Shortcut(i) is int destination)
                {
                    bool first=i is 0 or 8;uint tint=first?0xffe8db85:0xfff0add3;
                    var a=p+new Vector2(.18f,.92f)*tile;var b=p+new Vector2(4.82f,1.41f)*tile;
                    string shortcut=$"SKYFERRY {(first?'A':'B')} ↔ {CaseBoard.Names[destination]}";
                    draw.AddRectFilled(a,b,0xe83a2c1b,3*unit);draw.AddRect(a,b,tint,3*unit);
                    float small=Math.Min(tile*.26f,ImGui.GetFontSize()*4.40f*tile/Math.Max(1,ImGui.CalcTextSize(shortcut).X));
                    PokerLabel(draw,shortcut,(a+b)*.5f,small,tint);
                }
            }
            if(legal)
            {
                var a=p+new Vector2(3.68f,3.35f)*tile;var b=p+new Vector2(4.85f,3.84f)*tile;
                draw.AddRectFilled(a,b,0xff92d3f1,3*unit);
                PokerLabel(draw,$"{reachable[i]} moves",(a+b)*.5f,tile*.24f,0xff25394c);
            }
            draw.PopClipRect();
            if(pointer.X>=x-1&&pointer.X<x+4&&pointer.Y>=y-1&&pointer.Y<y+3)target=i;
        }
        foreach(var door in CaseBoard.Doors)
        {
            var center=At(door.X,door.Y)+new Vector2(tile*.5f);
            var normal=new Vector2(door.RoadX-door.X,door.RoadY-door.Y);
            center+=normal*(tile*.46f);
            var half=normal.X==0?new Vector2(.29f,.085f):new Vector2(.085f,.29f);
            draw.AddRectFilled(center-half*tile-new Vector2(2*unit),center+half*tile+new Vector2(2*unit),0xff203348,2*unit);
            draw.AddRect(center-half*tile-new Vector2(2*unit),center+half*tile+new Vector2(2*unit),0xff8cd5f9,2*unit);
            draw.AddRectFilled(center-half*tile,center+half*tile,0xff6eb8e8,1);
        }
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
            if(CaseBoard.IsRoom(node))
            {
                draw.AddCircleFilled(center+new Vector2(0,tile*.12f),tile*.24f,CaseTokenColors[seat]);
                DrawFig(draw,seat,center-new Vector2(tile*.40f,tile*.52f),center+new Vector2(tile*.40f,tile*.30f));
                center+=new Vector2(tile*.26f,tile*.20f);
            }
            draw.AddCircleFilled(center,tile*.21f,CaseTokenColors[seat]);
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
