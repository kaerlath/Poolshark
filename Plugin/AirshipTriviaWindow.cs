using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private int skySelected,skyColor;
    private static readonly uint[] SkyPalette=[0xff6560e4,0xff5dc1ea,0xff83ba68,0xffe6b854,0xffdd83aa,0xffc8e6f1,0xff5d96dd,0xff817566,0xffeab7bb,0xff919a9b];
    private static readonly uint[] TrialPalette=[0xffd8cd83,0xff91cea0,0xffc1a2df,0xff7ac5eb,0xffe5abb3,0xff869ae6];
    private static readonly (string Name,uint Color)[] SkyCaptainColors=[("Cyan",0xffffdc4c),("Coral",0xff6f66ff),("Gold",0xff57dcff),("Violet",0xfffc8aca),("Emerald",0xff80ed78)];
    private static readonly uint[] SeatPalette=[0xfff1ea8c,0xff6cb4f0,0xffeaa9db,0xff87d2a2,0xffb3c3f3,0xffa9a9fa];

    private void PartyHeading(BoardGameView state,int viewer,Func<int,string> player)
    {
        DisplayHeading(state.Kind==BoardGameKind.Skyline?BoardGame.SkylineTitle:BoardGame.BrightTrialTitle);
        AccentText(state.Finished?state.Winners.Length==0?"Game complete":$"Winner · {string.Join(" / ",state.Winners.Select(player))}":state.Turn==viewer?"Your turn":$"{player(state.Turn)} to play");
        ImGui.TextWrapped(state.Message);
    }

    private void DrawSkyline(BoardGameView state,int viewer,bool canAct,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        if(state.Skyline is not {} view)return;
        PartyHeading(state,viewer,player);
        ImGui.TextUnformatted($"{BoardGame.SkyPorts.Length} skyports · {BoardGame.SkyRoutes.Length} airways · {view.ContractDeck} contracts available");
        ImGui.TextDisabled("Segmented = open  |  Solid, numbered = claimed by captain");
        float avail=ImGui.GetContentRegionAvail().X;
        bool columns=avail>=850*unit;
        if(ImGui.BeginChild("##skyline-view",Vector2.Zero,false))
        {
            if(columns&&ImGui.BeginTable("##skyline-columns",2,ImGuiTableFlags.SizingStretchProp))
            {
                ImGui.TableSetupColumn("Chart",ImGuiTableColumnFlags.WidthStretch,3);
                ImGui.TableSetupColumn("Captain",ImGuiTableColumnFlags.WidthStretch,1);
                ImGui.TableNextColumn();DrawSkylineMap(view,unit,player);DrawFleetCards(view,canAct,unit,act);
                ImGui.TableNextColumn();DrawSkylineDetails(state,view,viewer,canAct,player,act);ImGui.EndTable();
            }
            else{DrawSkylineMap(view,unit,player);DrawFleetCards(view,canAct,unit,act);DrawSkylineDetails(state,view,viewer,canAct,player,act);}
        }
        ImGui.EndChild();
    }
    private void DrawSkylineMap(SkylineView view,float unit,Func<int,string> player)
    {
        float w=Math.Max(100,ImGui.GetContentRegionAvail().X),h=w/1.5f;
        var p=ImGui.GetCursorScreenPos();var size=new Vector2(w,h);
        var draw=ImGui.GetWindowDrawList();
        Vector2 At(int i)=>p+new Vector2(BoardGame.SkyPorts[i].X*w,BoardGame.SkyPorts[i].Y*h);
        ImGui.InvisibleButton("##skyline-map",size);
        bool hovered=ImGui.IsItemHovered();var mouse=ImGui.GetMousePos();
        draw.AddRectFilled(p,p+size,0xff402d1b,5*unit);
        draw.AddRectFilledMultiColor(p,p+size,0xff705138,0xff4f3a26,0xff372a17,0xff57432c);
        for(int band=0;band<3;band++)
        {
            var a=p+new Vector2(w*(.035f+band*.33f),h*.045f);
            var b=p+new Vector2(w*(.315f+band*.33f),h*.955f);
            draw.AddRectFilled(a,b,0xff66765b,25*unit);
            draw.AddRect(a,b,0xff9b9e7c,25*unit);
        }
        int targeted=-1;float distance=10*unit;
        // Draw open airways first so claimed routes remain prominent at crossings.
        for(int pass=0;pass<2;pass++)
        for(int i=0;i<BoardGame.SkyRoutes.Length;i++)
        {
            int owner=view.Owners[i];
            bool claimed=owner>=0;
            if(claimed!=(pass==1))continue;
            var r=BoardGame.SkyRoutes[i];var a=At(r.A);var b=At(r.B);
            var dir=Vector2.Normalize(b-a);var perp=new Vector2(-dir.Y,dir.X);
            a+=perp*r.Offset*5*unit+dir*9*unit;b+=perp*r.Offset*5*unit-dir*9*unit;
            if(hovered)
            {
                var delta=b-a;float t=Math.Clamp(Vector2.Dot(mouse-a,delta)/delta.LengthSquared(),0,1);
                float d=Vector2.Distance(mouse,a+delta*t);if(d<distance){targeted=i;distance=d;}
            }
            if(claimed)
            {
                uint ownerColor=SkyCaptainColors[owner].Color;
                if(i==skySelected)draw.AddLine(a,b,0xffeeece0,12*unit);
                draw.AddLine(a,b,0xff18202a,9.5f*unit);
                draw.AddLine(a,b,ownerColor,7*unit);
                // Fine, dark separators keep the route's fleet length readable.
                for(int k=1;k<r.Length;k++)
                {
                    var point=Vector2.Lerp(a,b,(float)k/r.Length);
                    draw.AddLine(point-perp*2.5f*unit,point+perp*2.5f*unit,0xff27303d,1.2f*unit);
                }
                float markerPosition=r.Offset<0?.36f:r.Offset>0?.64f:.5f;
                var marker=Vector2.Lerp(a,b,markerPosition);
                float radius=7*unit;
                draw.AddCircleFilled(marker,radius+1.5f*unit,0xff19232c,18);
                draw.AddCircleFilled(marker,radius,ownerColor,18);
                PokerLabel(draw,(owner+1).ToString(),marker,10*unit,0xff18212b);
            }
            else
            {
                if(i==skySelected)draw.AddLine(a,b,0xffeeece0,9*unit);
                for(int k=0;k<r.Length;k++)
                {
                    var start=Vector2.Lerp(a,b,(k+.10f)/r.Length);var end=Vector2.Lerp(a,b,(k+.90f)/r.Length);
                    draw.AddLine(start,end,0xff30251d,6*unit);
                    draw.AddLine(start,end,SkyPalette[r.Color],3.6f*unit);
                }
            }
        }
        for(int i=0;i<BoardGame.SkyPorts.Length;i++)
        {
            var at=At(i);bool major=i is 0 or 3 or 4 or 6 or 13 or 17 or 19 or 21 or 30 or 33;
            draw.AddCircleFilled(at,major?7*unit:5*unit,0xff30251d);
            draw.AddCircle(at,major?7*unit:5*unit,0xffc0d9e4,12,1.5f*unit);
            PokerLabel(draw,BoardGame.SkyPorts[i].Name,at-new Vector2(0,12*unit),Math.Min(ImGui.GetFontSize(),w/82),0xffe9e9ff);
        }
        draw.AddRect(p,p+size,0xffa6c6d8,5*unit);
        if(targeted>=0)
        {
            var r=BoardGame.SkyRoutes[targeted];
            int owner=view.Owners[targeted];
            string status=owner>=0?$"Claimed by {player(owner)} ({SkyCaptainColors[owner].Name})":$"Available · {BoardGame.FleetColors[r.Color]} cards";
            ImGui.SetTooltip($"{BoardGame.SkyPorts[r.A].Name} → {BoardGame.SkyPorts[r.B].Name} · {r.Length} airships\n{status}");
            if(ImGui.IsMouseClicked(ImGuiMouseButton.Left)){skySelected=targeted;skyColor=r.Color==9?0:r.Color;}
        }
    }

    private void DrawFleetCards(SkylineView view,bool canAct,float unit,Action<BoardMove> act)
    {
        AccentText("YOUR FLEET CARDS");
        if(view.Hand is {} hand)
        {
            float size=Math.Clamp((ImGui.GetContentRegionAvail().X-8*ImGui.GetStyle().ItemSpacing.X)/9,48*unit,92*unit);
            for(int i=0;i<hand.Length;i++)
            {
                if(i>0&&ImGui.GetItemRectMax().X+size<=ImGui.GetWindowPos().X+ImGui.GetWindowWidth()-16*unit)ImGui.SameLine();
                var p=ImGui.GetCursorScreenPos();var draw=ImGui.GetWindowDrawList();ImGui.Dummy(new Vector2(size,size*1.15f));
                draw.AddRectFilled(p,p+new Vector2(size,size*1.15f),SkyPalette[i],5*unit);draw.AddRect(p+new Vector2(3*unit),p+new Vector2(size-3*unit,size*1.15f-3*unit),0xfff2e4d6,4*unit);
                PokerLabel(draw,BoardGame.FleetColors[i],p+new Vector2(size*.5f,size*.2f),Math.Min(ImGui.GetFontSize(),size/6),0xff2b2319);
                var center=p+new Vector2(size*.5f,size*.52f);
                draw.AddCircleFilled(center-new Vector2(0,size*.06f),size*.20f,0xffe5d4aa);draw.AddLine(center-new Vector2(size*.15f,size*.21f),center+new Vector2(size*.15f,size*.08f),0xff8c7752,1.5f*unit);draw.AddLine(center+new Vector2(size*.15f,-size*.21f),center+new Vector2(-size*.15f,size*.08f),0xff8c7752,1.5f*unit);draw.AddTriangleFilled(center+new Vector2(-size*.30f,size*.10f),center+new Vector2(size*.30f,size*.10f),center+new Vector2(size*.10f,size*.22f),0xff443528);draw.AddRectFilled(center+new Vector2(-size*.14f,size*.07f),center+new Vector2(size*.14f,size*.16f),0xffa9c4d0,2*unit);
                PokerLabel(draw,hand[i].ToString(),p+new Vector2(size*.5f,size*.9f),size*.27f,0xff251c15);
            }
        }
        else ImGui.TextDisabled("Fleet cards are private.");
        AccentText($"MARKET · {view.Deck} cards in reserve");
        ImGui.BeginDisabled(!canAct||view.Draws>=2);
        for(int i=0;i<view.Market.Length;i++)
        {
            int c=view.Market[i];if(i>0)ImGui.SameLine();
            ImGui.BeginDisabled(c<0||view.Draws>0&&c==8);
            if(ImGui.Button($"{(c<0?"Empty":BoardGame.FleetColors[c])}##market{i}"))act(new("sky-draw",i));
            ImGui.EndDisabled();
        }
        ImGui.BeginDisabled(view.Deck==0);
        if(ImGui.Button("Draw blind"))act(new("sky-draw",-1));
        ImGui.EndDisabled();
        ImGui.SameLine();if(ImGui.Button("End turn"))act(new("sky-pass"));
        ImGui.EndDisabled();
    }

    private void DrawSkylineDetails(BoardGameView state,SkylineView view,int viewer,bool canAct,Func<int,string> player,Action<BoardMove> act)
    {
        AccentText("CAPTAINS");
        for(int i=0;i<state.SeatCount;i++)
        {
            var captain=SkyCaptainColors[i];
            var marker=ImGui.GetCursorScreenPos();
            float badge=ImGui.GetFrameHeight();
            var draw=ImGui.GetWindowDrawList();
            draw.AddCircleFilled(marker+new Vector2(badge/2),badge*.44f,captain.Color,20);
            PokerLabel(draw,(i+1).ToString(),marker+new Vector2(badge/2),badge*.60f,0xff19232c);
            ImGui.Dummy(new Vector2(badge));
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Text,captain.Color);
            using(fonts.Display?.Push())ImGui.TextWrapped(player(i)+(state.Turn==i&&!state.Finished?" · to play":""));
            ImGui.PopStyleColor();
            ImGui.TextWrapped($"{captain.Name} · {state.Totals[i]} pts · {view.Fleets[i]} airships · {view.HandCounts[i]} cards{(state.Conceded[i]?" · Conceded":"")}");
        }
        if(view.FinalTurns>=0)ImGui.TextWrapped($"Final flights · {view.FinalTurns} turns remaining");
        ImGui.Separator();AccentText("VOYAGE CONTRACTS");
        if(view.Contracts is {} contracts)
            for(int i=0;i<contracts.Length;i++)
            {
                var c=contracts[i];ImGui.TextWrapped($"{BoardGame.SkyPorts[c.A].Name} → {BoardGame.SkyPorts[c.B].Name} · {c.Points} pts");
                ImGui.TextDisabled(view.Connected?[i]==true?"Connected":"Awaiting connection");
            }
        else ImGui.TextDisabled("Voyage contracts are private.");
        ImGui.BeginDisabled(!canAct||view.Draws>0||view.ContractDeck==0);
        if(ImGui.Button("Draw voyage contract"))act(new("sky-contract"));
        ImGui.EndDisabled();
        ImGui.Separator();AccentText("SELECT AIRWAY");
        skySelected=Math.Clamp(skySelected,0,BoardGame.SkyRoutes.Length-1);
        var route=BoardGame.SkyRoutes[skySelected];
        ImGui.SetNextItemWidth(-1);
        if(ImGui.BeginCombo("##airway-route",$"{BoardGame.SkyPorts[route.A].Name} → {BoardGame.SkyPorts[route.B].Name}"))
        {
            for(int i=0;i<BoardGame.SkyRoutes.Length;i++)
            {
                var r=BoardGame.SkyRoutes[i];
                if(ImGui.Selectable($"{BoardGame.SkyPorts[r.A].Name} → {BoardGame.SkyPorts[r.B].Name} · {BoardGame.FleetColors[r.Color]} {r.Length}##{i}",i==skySelected)){skySelected=i;skyColor=r.Color==9?0:r.Color;}
            }
            ImGui.EndCombo();
        }
        route=BoardGame.SkyRoutes[skySelected];
        ImGui.TextWrapped($"{route.Length} airships · {BoardGame.FleetColors[route.Color]}");
        if(view.Owners[skySelected]>=0)
        {
            int owner=view.Owners[skySelected];
            ImGui.TextColored(SkyCaptainColors[owner].Color,$"Claimed by {player(owner)} ({SkyCaptainColors[owner].Name})");
        }
        if(route.Color==9)
        {
            if(ImGui.BeginCombo("Fleet color",BoardGame.FleetColors[Math.Clamp(skyColor,0,7)]))
            {
                for(int i=0;i<8;i++)if(ImGui.Selectable(BoardGame.FleetColors[i],skyColor==i))skyColor=i;
                ImGui.EndCombo();
            }
        }
        else skyColor=route.Color;
        bool enough=view.Hand is {} hand&&hand[skyColor]+hand[8]>=route.Length&&viewer>=0&&view.Fleets[viewer]>=route.Length;
        ImGui.BeginDisabled(!canAct||view.Draws>0||view.Owners[skySelected]>=0||!enough);
        if(CyanButton("Deploy fleet"))act(new("sky-claim",skySelected,Color:skyColor));
        ImGui.EndDisabled();
    }

    private (string Game,long Revision) trialRollKey;
    private long trialRollStarted,trialRollEnds;
    private DiceMotion trialRollMotion;

    private void DrawBrightTrial(BoardGameView state,int viewer,bool canAct,bool waiting,bool onlineGame,float unit,string game,Func<int,string> player,Action<BoardMove> act)
    {
        if(state.BrightTrial is not {} view)return;
        long now=Environment.TickCount64;
        if(trialRollKey.Game!=game)
        {
            trialRollKey=(game,-1);
            trialRollStarted=trialRollEnds=0;
        }
        if(!state.Finished&&view.Phase=="move"&&view.Die>0&&trialRollKey.Revision!=state.ActionRevision)
        {
            trialRollKey=(game,state.ActionRevision);
            // All viewers derive the same motion from the accepted action rather than from its face.
            uint seed=2166136261;
            foreach(char ch in game)seed=unchecked((seed^ch)*16777619);
            seed=unchecked((seed^(uint)state.ActionRevision)*16777619);
            seed=state.DiceRoll?.Seed??seed;
            int duration=1150+(int)(seed%401);
            trialRollMotion=DiceMotion.For(seed,0,1,duration);
            trialRollStarted=now;
            PlayDiceRollSound(1);
            trialRollEnds=now+duration;
        }
        if(view.Die==0||state.Finished)trialRollEnds=0;
        bool rolling=now<trialRollEnds;
        PartyHeading(rolling?state with {Message="Rolling for movement…"}:state,viewer,player);
        if(view.LastAnswer is {} result)
        {
            AccentText("LAST ANSWER");
            ImGui.TextWrapped($"{player(result.Seat)} · {(result.TimedOut?"Time expired":result.Correct?"Correct":"Incorrect")} · {result.Answer}");
            if(result.SealAwarded)
            {
                using(fonts.Display?.Push())ImGui.TextColored(TrialPalette[result.Category],$"SEAL EARNED · {BoardGame.TrialCategories[result.Category]}");
                ImGui.TextUnformatted($"{result.SealCount}/6 collected");
            }
            else if(result.Correct&&result.Category>=0)ImGui.TextWrapped($"{BoardGame.TrialCategories[result.Category]} seal already collected.");
        }
        bool columns=ImGui.GetContentRegionAvail().X>=720*unit;
        if(ImGui.BeginChild("##trial-layout",Vector2.Zero,false))
        {
            if(columns&&ImGui.BeginTable("##trial-columns",2,ImGuiTableFlags.SizingStretchProp))
            {
                ImGui.TableSetupColumn("Board",ImGuiTableColumnFlags.WidthStretch,2.25f);
                ImGui.TableSetupColumn("Trial",ImGuiTableColumnFlags.WidthStretch,1);
                ImGui.TableNextColumn();DrawTrialMap(view,canAct&&!rolling,rolling,unit,act);
                ImGui.TableNextColumn();DrawTrialQuestion(state,view,canAct&&!rolling,waiting,onlineGame,now,unit,player,act);DrawTrialRollTray(view,state.DiceRoll,canAct,rolling,now,unit,act);DrawTrialDetails(state,view,player);
                ImGui.EndTable();
            }
            else
            {
                DrawTrialQuestion(state,view,canAct&&!rolling,waiting,onlineGame,now,unit,player,act);
                DrawTrialRollTray(view,state.DiceRoll,canAct,rolling,now,unit,act);
                DrawTrialMap(view,canAct&&!rolling,rolling,unit,act);
                DrawTrialDetails(state,view,player);
            }
        }
        ImGui.EndChild();
    }

    private void DrawTrialRollTray(BrightTrialView view,BoardDiceRoll? roll,bool canAct,bool rolling,long now,float unit,Action<BoardMove> act)
    {
        AccentText("MOVEMENT DICE");
        float width=Math.Max(1,ImGui.GetContentRegionAvail().X);
        float height=135*unit;
        var origin=ImGui.GetCursorScreenPos();
        var draw=ImGui.GetWindowDrawList();
        var appearance=CurrentDiceAppearance(roll);
        DrawDiceTraySurface(draw,origin,new Vector2(width,height),unit,appearance.Felt);
        float size=Math.Min(76*unit,width*.36f);
        var center=origin+new Vector2(width*.5f,height*.57f);
        float progress=rolling?trialRollMotion.Progress(now-trialRollStarted):1;
        var offset=rolling?trialRollMotion.Offset(progress,new Vector2(width*.65f,height)):Vector2.Zero;
        var rotation=rolling?trialRollMotion.Rotation(progress,Quaternion.Identity):Quaternion.Identity;
        draw.PushClipRect(origin,origin+new Vector2(width,height),true);
        if(view.Die>0)
        {
            draw.AddCircleFilled(center+new Vector2(offset.X,size*.37f),size*.45f,0x500a0810);
            DrawTrayDie(draw,center+offset,size,view.Die,rotation,false,appearance.Skin,appearance.Texture,appearance.Pips,appearance.Effect,
                trialRollEnds>0?now-trialRollEnds:-1,roll?.Seed??unchecked((uint)trialRollStarted));
        }
        else PokerLabel(draw,"Ready to roll",center,Math.Min(18*unit,width*.085f),appearance.Felt.Text);
        draw.PopClipRect();
        ImGui.Dummy(new Vector2(width,height));
        if(view.Phase=="roll")
        {
            ImGui.BeginDisabled(!canAct||rolling);
            if(CyanButton("Roll for movement"))act(new("trial-roll"));
            ImGui.EndDisabled();
        }
        else if(rolling)AccentText("Rolling…");
        else if(view.Die>0)
        {
            AccentText($"ROLLED {view.Die}");
            if(view.Phase=="move")ImGui.TextWrapped("Choose a highlighted destination exactly this many spaces away.");
        }
        ImGui.Separator();
    }

    private void DrawTrialMap(BrightTrialView view,bool canAct,bool rolling,float unit,Action<BoardMove> act)
    {
        float size=Math.Max(100,Math.Min(ImGui.GetContentRegionAvail().X,Math.Max(300*unit,ImGui.GetContentRegionAvail().Y-10*unit)));
        var p=ImGui.GetCursorScreenPos();var draw=ImGui.GetWindowDrawList();
        Vector2 At(int i)=>p+new Vector2(BoardGame.TrialSpaces[i].X,BoardGame.TrialSpaces[i].Y)*size;
        ImGui.InvisibleButton("##trial-map",new Vector2(size));bool hovered=ImGui.IsItemHovered();var mouse=ImGui.GetMousePos();
        draw.AddRectFilled(p,p+new Vector2(size),0xff302335,8*unit);
        draw.AddRectFilledMultiColor(p,p+new Vector2(size),0xff533f46,0xff452b36,0xff322538,0xff402b37);
        var center=p+new Vector2(size/2);
        draw.AddCircle(center,size*.43f,0xffbdbd88,100,2*unit);
        draw.AddCircle(center,size*.27f,0xffbdbd88,100,2*unit);
        int chosen=-1;
        for(int i=0;i<BoardGame.TrialSpaces.Length;i++)
        {
            var space=BoardGame.TrialSpaces[i];
            foreach(int next in space.Links)if(next>i)draw.AddLine(At(i),At(next),0xffa2928b,3*unit);
        }
        for(int i=0;i<BoardGame.TrialSpaces.Length;i++)
        {
            var space=BoardGame.TrialSpaces[i];var at=At(i);bool centerNode=i==BoardGame.TrialCenter;
            float r=centerNode?size*.065f:size*.032f;
            uint color=space.Category<0?0xffb08b62:TrialPalette[space.Category];
            bool available=!rolling&&view.Destinations.Contains(i);draw.AddCircleFilled(at,r,color,24);
            draw.AddCircle(at,r,available?0xffd3ffff:0xff271e22,24,available?3*unit:2*unit);
            if(space.Seal)draw.AddCircle(at,r+3*unit,0xff6ed5ff,24,2*unit);
            PokerLabel(draw,centerNode?"TRIAL":space.Category<0?"+":BoardGame.TrialCategories[space.Category][..1],at,Math.Min(size*.025f,20*unit),0xff30251d);
            if(hovered&&Vector2.Distance(mouse,at)<r){chosen=i;ImGui.SetTooltip(centerNode?"Grand Trial · collect all six seals":space.Category<0?"Choose a category · correct answers earn its seal":BoardGame.TrialCategories[space.Category]+" question · earn its seal if uncollected");}
        }
        for(int seat=0;seat<view.Positions.Length;seat++)
        {
            var a=At(view.Positions[seat])+new Vector2((seat%3-1)*size*.018f,(seat/3-1)*size*.018f);
            draw.AddCircleFilled(a,size*.014f,SeatPalette[seat],16);PokerLabel(draw,(seat+1).ToString(),a,size*.017f,0xff30251d);
        }
        if(canAct&&chosen>=0&&view.Destinations.Contains(chosen)&&ImGui.IsMouseClicked(ImGuiMouseButton.Left))act(new("trial-move",chosen));
        draw.AddRect(p,p+new Vector2(size),0xffb7c9da,8*unit);
    }
    private void DrawTrialDetails(BoardGameView state,BrightTrialView view,Func<int,string> player)
    {
        AccentText("SIX SEALS");
        ImGui.TextWrapped("Answer a question correctly to collect its category seal.");
        for(int c=0;c<6;c++){ImGui.TextColored(new Vector4((TrialPalette[c]&255)/255f,((TrialPalette[c]>>8)&255)/255f,((TrialPalette[c]>>16)&255)/255f,1),$"{BoardGame.TrialCategories[c][..1]} · {BoardGame.TrialCategories[c]}");}
        for(int s=0;s<state.SeatCount;s++)
        {
            ImGui.TextWrapped($"{s+1} · {player(s)} · {System.Numerics.BitOperations.PopCount((uint)view.Seals[s])}/6{(state.Conceded[s]?" · Conceded":"")}");
            for(int c=0;c<6;c++)
            {
                if(c>0)ImGui.SameLine();
                var p=ImGui.GetCursorScreenPos();var size=ImGui.GetFrameHeight()*1.35f;ImGui.Dummy(new Vector2(size));
                ImGui.GetWindowDrawList().AddCircleFilled(p+new Vector2(size/2),size*.43f,(view.Seals[s]&(1<<c))!=0?TrialPalette[c]:0xff65574b);
                PokerLabel(ImGui.GetWindowDrawList(),BoardGame.TrialCategories[c][..1],p+new Vector2(size/2),ImGui.GetFontSize(),0xffe9e9f3);
            }
        }
        ImGui.Separator();
        ImGui.TextWrapped("Collect all six category seals and reach the Grand Trial with an exact roll.");
    }

    private void DrawTrialQuestion(BoardGameView state,BrightTrialView view,bool canAct,bool waiting,bool onlineGame,long now,float unit,Func<int,string> player,Action<BoardMove> act)
    {
        if(view.Phase=="category")
        {
            AccentText("CHOOSE A CATEGORY");
            ImGui.BeginDisabled(!canAct);
            for(int i=0;i<6;i++)if(ImGui.Button(BoardGame.TrialCategories[i]))act(new("trial-category",i));
            ImGui.EndDisabled();
            ImGui.Separator();
            return;
        }
        if(view.Question is not {} q||state.Finished)return;
        bool connected=!onlineGame||online.Connected;
        bool running=connected&&!waiting&&view.AnswerMs.HasValue;
        int? seconds=view.AnswerMs is int ms?(int)Math.Ceiling(Math.Max(0,ms-(onlineGame&&running?Math.Max(0,now-view.ReceivedAt):0))/1000d):null;
        DrawTableClock("ANSWER TIMER",seconds,running,waiting?"Paused · waiting for players":!connected?"Disconnected":$"{player(state.Turn)} to answer",ImGui.GetContentRegionAvail().X,unit);
        AccentText(view.Category<0?"GRAND TRIAL":BoardGame.TrialCategories[view.Category].ToUpperInvariant());
        if(view.Category>=0)ImGui.TextWrapped((view.Seals[state.Turn]&(1<<view.Category))==0?$"Correct answer earns the {BoardGame.TrialCategories[view.Category]} seal.":"This category seal is already collected.");
        ImGui.TextWrapped(q.Text);
        ImGui.BeginDisabled(!canAct||seconds==0);
        for(int i=0;i<q.Answers.Length;i++)if(ImGui.Button($"{q.Answers[i]}##answer{i}",new Vector2(-1,0)))act(new("trial-answer",i));
        ImGui.EndDisabled();
        ImGui.Separator();
    }
}






