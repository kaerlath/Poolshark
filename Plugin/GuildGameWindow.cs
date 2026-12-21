using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private int guildRounds=12,guildSelected,guildRoute,guildOfferGold,guildBid;
    private bool guildShowHoldings,openGuildOffer;
    private readonly HashSet<int> guildOfferDeeds=[];
    private long displayedGuildOffer;
    private string displayedGuildGame="";
    private long shownGuildMove,guildMoveAt,guildDiceAt,shownGuildRoll;
    private int lastGuildActor=-1;
    private string lastGuildPhase="";
    private readonly DiceMotion[] guildDiceMotion=new DiceMotion[2];
    private static readonly int[] guildRoundChoices=[8,12,16,0];

    private void DrawGuildFormat()
    {
        ImGui.TextUnformatted("Game length");
        ImGui.SetNextItemWidth(-1);
        if(!ImGui.BeginCombo("##guild-rounds",guildRounds==0?"Last player standing":$"{guildRounds} rounds"))return;
        foreach(int rounds in guildRoundChoices)
            if(ImGui.Selectable(rounds==0?"Last player standing":$"{rounds} rounds",guildRounds==rounds))guildRounds=rounds;
        ImGui.EndCombo();
    }

    private void DrawGuildGame(BoardGameView state,int viewer,int resultViewer,bool waiting,bool canAct,float unit,
        string game,Func<int,string> player,Action<BoardMove> act)
    {
        if(state.Guild is not { } view)return;
        long now=Environment.TickCount64;
        if(displayedGuildGame!=game)
        {
            displayedGuildGame=game;guildSelected=guildRoute=0;guildMoveAt=0;guildDiceAt=0;shownGuildRoll=0;
            shownGuildMove=view.MoveNumber;displayedGuildOffer=0;lastGuildActor=-1;lastGuildPhase="";
        }
        if(view.MoveNumber!=shownGuildMove){shownGuildMove=view.MoveNumber;guildMoveAt=now;}
        if(state.DiceRoll is { } roll&&roll.Revision!=shownGuildRoll||
           state.DiceRoll is null&&view.Phase=="route"&&(view.Actor!=lastGuildActor||view.Phase!=lastGuildPhase))
        {
            shownGuildRoll=state.DiceRoll?.Revision??0;
            guildDiceAt=now;guildRoute=0;
            PlayDiceRollSound(2);
            uint seed=state.DiceRoll?.Seed??(uint)Random.Shared.NextInt64(0,1L<<32);
            for(int i=0;i<2;i++)guildDiceMotion[i]=DiceMotion.For(seed,i,2,950);
        }
        lastGuildActor=view.Actor;lastGuildPhase=view.Phase;
        bool rolling=guildDiceAt!=0&&now-guildDiceAt<950;
        bool moving=guildMoveAt!=0&&now-guildMoveAt<view.LastRoute.Length*135;
        DisplayHeading(BoardGame.GuildTitle);
        AccentText(state.Finished
            ?state.Winners.Length==1?(state.Winners[0]==resultViewer?"You win":$"{player(state.Winners[0])} wins"):"Game complete"
            :waiting?"Waiting for players":view.Actor==viewer?"Your turn":$"{player(view.Actor)} to play");
        ImGui.SameLine();
        ImGui.TextUnformatted(view.RoundLimit==0?$"Round {view.Round} · Last player standing":$"Round {view.Round} / {view.RoundLimit}");
        if(ImGui.BeginChild("##guild-layout",Vector2.Zero,false))
        {
            var budget=ClassicLayoutBudget(unit);float padding=ImGui.GetStyle().CellPadding.X;
            bool wide=budget.X>=760*unit;
            float sidebarWidth=Math.Clamp(budget.X*.28f,280*unit,480*unit);
            float boardSize=Math.Max(12,MathF.Floor(Math.Min(wide?budget.X-sidebarWidth-4*padding:budget.X,budget.Y-12*unit)));
            if(wide&&ImGui.BeginTable("##guild-board-columns",2,ImGuiTableFlags.SizingFixedFit,new Vector2(budget.X,0)))
            {
                ImGui.TableSetupColumn("Board",ImGuiTableColumnFlags.WidthFixed,boardSize);
                ImGui.TableSetupColumn("Details",ImGuiTableColumnFlags.WidthStretch,1);
                ImGui.TableNextColumn();DrawGuildBoard(view,state.Conceded,state.DiceRoll,viewer,canAct&&!moving&&!rolling,unit,boardSize,now,rolling,moving,act);
                ImGui.TableNextColumn();DrawGuildSidebar(state,view,viewer,canAct&&!moving&&!rolling,waiting,unit,player,act);
                ImGui.EndTable();
            }
            else
            {
                DrawGuildBoard(view,state.Conceded,state.DiceRoll,viewer,canAct&&!moving&&!rolling,unit,boardSize,now,rolling,moving,act);
                DrawGuildSidebar(state,view,viewer,canAct&&!moving&&!rolling,waiting,unit,player,act);
            }
        }
        ImGui.EndChild();

    }

    private static uint DistrictColor(string district)
    {
        uint[] colors=[0xff72c58a,0xffc9a55b,0xffc792c6,0xff72b4f1,0xffc0a4f6,0xff71c4d8,0xff7297fa];
        int hash=0;
        foreach(char ch in district)hash=(hash*31+ch)&0xffff;
        return colors[hash%colors.Length];
    }

    private void DrawGuildBoard(GuildView view,bool[] conceded,BoardDiceRoll? roll,int viewer,bool canAct,float unit,float boardSize,long now,bool rolling,bool moving,Action<BoardMove> act)
    {
        float tile=boardSize/12;
        var edge=ImGui.GetCursorScreenPos();
        var origin=edge;
        Vector2 At(GuildSpace space)=>origin+new Vector2(space.X-1,space.Y-1)*tile;
        var draw=ImGui.GetWindowDrawList();
        draw.AddRectFilled(origin,origin+new Vector2(tile*12),0xff33291f,8*unit);
        if(ClassicArt("guild-city") is {} city)draw.AddImage(city.Handle,origin,origin+new Vector2(boardSize),Vector2.Zero,Vector2.One,0xffeeeeee);
        draw.AddRect(origin,origin+new Vector2(boardSize),0xff8bbad9,5*unit,ImDrawFlags.None,2*unit);
        var route=view.Routes.Length>0&&!rolling?view.Routes[Math.Clamp(guildRoute,0,view.Routes.Length-1)]:[];
        string district=BoardGame.GuildSpaces[guildSelected].District;
        ImGui.PushStyleColor(ImGuiCol.Button,0);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered,0);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive,0);
        for(int id=0;id<BoardGame.GuildSpaces.Count;id++)
        {
            var space=BoardGame.GuildSpaces[id];
            var p=At(space)+new Vector2(1);
            float size=tile-2;
            var end=p+new Vector2(size);
            ImGui.SetCursorScreenPos(p);
            if(ImGui.Button($"##guild-space-{id}",new(size)))
            {
                guildSelected=id;
                if(viewer>=0&&view.Deeds[id].Owner>=0&&view.Deeds[id].Owner!=viewer&&view.Trade is null)
                    openGuildOffer=true;
            }
            bool hover=ImGui.IsItemHovered();
            uint fill=space.Price==0?0xef3e3530u:id<44?0xeb675340u:0xeb42574bu;
            if(view.Deeds[id].Pledged)fill=0xec757575;
            draw.AddRectFilled(p,end,fill,5*unit);
            draw.AddRect(p,end,0xffb1aa8b,5*unit);
            if(space.District.Length>0)draw.AddRectFilled(p+new Vector2(2*unit),p+new Vector2(size-2*unit,Math.Max(5*unit,size*.10f)),DistrictColor(space.District),3*unit);
            if(view.Deeds[id].Owner>=0)
                draw.AddRect(p+new Vector2(2*unit),end-new Vector2(2*unit),ClassicPlayerColors[view.Deeds[id].Owner],4*unit,ImDrawFlags.None,2.5f*unit);
            int step=Array.IndexOf(route,id);
            if(step>=0||id==guildSelected||hover||guildShowHoldings&&viewer>=0&&view.Deeds[id].Owner==viewer||
                district.Length>0&&district==space.District)
                draw.AddRect(p,end,id==guildSelected||step>=0?CircuitCyan:0xffa0d3e0,4*unit);
            draw.PushClipRect(p,end,true);
            var words=space.Name.Split(' ',2);
            uint ink=0xfff4ebd9;
            float font=Math.Min(ImGui.GetFontSize()*1.12f,size*.21f);
            PokerLabel(draw,words[0],p+new Vector2(size*.5f,size*.34f),font,ink);
            if(words.Length>1)PokerLabel(draw,words[1],p+new Vector2(size*.5f,size*.59f),font,ink);
            string value=step>=0?$"Step {step+1}":view.Deeds[id].Pledged?"Pledged":view.Deeds[id].Level==5?"Guildhall":
                view.Deeds[id].Level>0?$"+{view.Deeds[id].Level}":space.Price>0?space.Price.ToString():id==0?"+200":"";
            if(value.Length>0)PokerLabel(draw,value,p+new Vector2(size*.5f,size*.83f),font*.90f,0xffa6d9ff);
            draw.PopClipRect();
            if(hover)ImGui.SetTooltip(space.Price>0?$"{space.Name} · {space.District} · {space.Price} gold":space.Name);
        }
        ImGui.PopStyleColor(3);
        var tray=origin+new Vector2(3.25f,3.25f)*tile;
        var trayEnd=origin+new Vector2(8.75f,8.75f)*tile;
        var appearance=CurrentDiceAppearance(roll);
        DrawDiceTraySurface(draw,tray,trayEnd-tray,unit,appearance.Felt);
        var center=(tray+trayEnd)*.5f;
        using(fonts.Display?.Push())PokerLabel(draw,"Guild & Gild",center-new Vector2(0,1.55f*tile),tile*.63f,appearance.Felt.Text);
        PokerLabel(draw,"THE MERCHANT CITY",center-new Vector2(0,.98f*tile),tile*.21f,appearance.Felt.Text);
        for(int i=0;i<2;i++)
        {
            float elapsed=now-guildDiceAt;
            float progress=rolling?guildDiceMotion[i].Progress(elapsed):1;
            var offset=rolling?guildDiceMotion[i].Offset(progress,new(tile,tile)):Vector2.Zero;
            var rotation=rolling?guildDiceMotion[i].Rotation(progress,Quaternion.Identity):Quaternion.Identity;
            DrawTrayDie(draw,center+new Vector2((i==0?-.64f:.64f)*tile,-.12f*tile)+offset,tile*.74f,
                (roll?.Faces.Length==2&&now<boardDiceRollUntil?roll.Faces[i]:view.Dice[i]),rotation,false,appearance.Skin,appearance.Texture,appearance.Pips,appearance.Effect,
                guildDiceAt>0?now-guildDiceAt-950:-1,unchecked((roll?.Seed??(uint)guildDiceAt)+(uint)i));
        }
        ImGui.SetCursorScreenPos(center+new Vector2(-1.58f,1.16f)*tile);
        ImGui.BeginDisabled(!canAct||view.Phase!="roll");
        using(fonts.Display?.Push())if(CyanButton("ROLL DICE",new Vector2(3.16f*tile,.6f*tile)))act(new("roll"));
        ImGui.EndDisabled();

        for(int seat=0;seat<view.Position.Length;seat++)
        {
            if(conceded[seat])continue;
            int node=view.Position[seat];
            Vector2 position=At(BoardGame.GuildSpaces[node]);
            if(moving&&seat==view.Mover)
            {
                float t=(now-guildMoveAt)/135f;
                int step=Math.Min((int)t,view.LastRoute.Length-1);
                var destination=At(BoardGame.GuildSpaces[view.LastRoute[step]]);
                var prior=At(BoardGame.GuildSpaces[step==0?view.MoveOrigin:view.LastRoute[step-1]]);
                position=Vector2.Lerp(prior,destination,t-step)-new Vector2(0,MathF.Sin((t-step)*MathF.PI)*tile*.14f);
            }
            var occupants=Enumerable.Range(0,view.Position.Length).Where(s=>!conceded[s]&&view.Position[s]==node).ToArray();
            int index=Array.IndexOf(occupants,seat);
            int columns=occupants.Length<=4?Math.Min(2,occupants.Length):3;
            int rows=(occupants.Length+columns-1)/columns;
            float scale=occupants.Length==1?.68f:occupants.Length<=4?.42f:.29f;
            Vector2 offset;
            if(occupants.Length==1)offset=new(.5f,.75f);
            else
            {
                int row=index/columns;
                int rowCount=Math.Min(columns,occupants.Length-row*columns);
                float x=.5f+(index%columns-(rowCount-1)/2f)*scale;
                float y=occupants.Length<=4?.56f+row*.29f:.5f+(row-(rows-1)/2f)*.30f;
                offset=new(x,y);
            }
            var token=position+offset*tile;
            float half=tile*scale/2;
            draw.AddCircleFilled(token+new Vector2(0,half*.45f),half*.85f,ClassicPlayerColors[seat]);
            DrawFig(draw,view.Tokens?[seat]??seat,token-new Vector2(half),token+new Vector2(half));
            var badge=token+new Vector2(half*.75f,half*.70f);draw.AddCircleFilled(badge,half*.38f,0xff26313c);
            PokerLabel(draw,(seat+1).ToString(),badge,half*.58f,0xffffffff);
        }
        ImGui.SetCursorScreenPos(edge+new Vector2(0,tile*12+7*unit));
        ImGui.Dummy(Vector2.Zero);
    }

    private void DrawGuildSidebar(BoardGameView state,GuildView view,int viewer,bool canAct,bool waiting,float unit,
        Func<int,string> player,Action<BoardMove> act)
    {
        AccentText("MERCHANTS");
        float rowHeight=(state.SeatCount>4?40:52)*unit;
        for(int i=0;i<state.SeatCount;i++)
        {
            float width=ImGui.GetContentRegionAvail().X;var p=ImGui.GetCursorScreenPos();var draw=ImGui.GetWindowDrawList();
            ImGui.Dummy(new Vector2(width,rowHeight));
            draw.AddRectFilled(p,p+new Vector2(width,rowHeight),i==view.Actor?0xff394b4c:0xff2e383b,5*unit);
            draw.AddRectFilled(p,p+new Vector2(4*unit,rowHeight),ClassicPlayerColors[i],3*unit);
            DrawFig(draw,view.Tokens?[i]??i,p+new Vector2(6*unit,2*unit),p+new Vector2(rowHeight,rowHeight-4*unit));
            draw.PushClipRect(p+new Vector2(rowHeight+3*unit,0),p+new Vector2(width,rowHeight),true);
            draw.AddText(p+new Vector2(rowHeight+3*unit,3*unit),ClassicPlayerColors[i],$"{i+1} · {player(i)}{(state.Conceded[i]?" · Out":"")}");
            draw.AddText(p+new Vector2(rowHeight+3*unit,rowHeight*.53f),0xffbde7ff,$"{view.Gold[i]} gold · {state.Totals[i]} net worth");
            draw.PopClipRect();
        }
        if(viewer>=0&&view.Tokens is not null&&view.TokenLocked is {} locked&&!locked[viewer]&&!state.Finished)
        {
            AccentText("CHOOSE YOUR FIGURINE");
            float w=ImGui.GetContentRegionAvail().X,gap=ImGui.GetStyle().ItemSpacing.X;
            int cols=Math.Clamp((int)((w+gap)/(55*unit+gap)),1,6);
            float tokenSize=Math.Max(1,Math.Min(65*unit,(w-(cols-1)*gap)/cols));
            ImGui.BeginDisabled(waiting||state.Conceded[viewer]);
            for(int i=0;i<12;i++)
            {
                if(i%cols!=0)ImGui.SameLine();ImGui.PushID(i);var p=ImGui.GetCursorScreenPos();var draw=ImGui.GetWindowDrawList();
                if(ImGui.InvisibleButton("##guild-figurine",new Vector2(tokenSize)))act(new("guild-token",i));
                draw.AddRectFilled(p,p+new Vector2(tokenSize),view.Tokens[viewer]==i?0xff66543c:0xff303939,5*unit);
                DrawFig(draw,i,p,p+new Vector2(tokenSize));if(view.Tokens[viewer]==i)draw.AddRect(p,p+new Vector2(tokenSize),CircuitCyan,4*unit,ImDrawFlags.None,2*unit);
                ImGui.PopID();
            }
            ImGui.EndDisabled();
        }
        ImGui.Separator();
        if(!state.Finished)DrawGuildActions(state,view,viewer,canAct,player,act);
        var selected=BoardGame.GuildSpaces[guildSelected];
        var deed=view.Deeds[guildSelected];
        DisplayHeading(selected.Name);
        if(selected.Price>0)
        {
            ImGui.TextWrapped($"{selected.District} · {selected.Price} gold · Rent {deed.Rent} · {(deed.Owner<0?"Unowned":player(deed.Owner))}");
            foreach(int id in Enumerable.Range(0,BoardGame.GuildSpaces.Count).Where(i=>BoardGame.GuildSpaces[i].District==selected.District))
            {
                if(ImGui.Selectable($"{BoardGame.GuildSpaces[id].Name} · {(view.Deeds[id].Owner<0?"Unowned":player(view.Deeds[id].Owner))}##deed-{id}",id==guildSelected))
                    guildSelected=id;
            }
            if(!state.Finished&&!waiting&&viewer>=0&&deed.Owner>=0&&deed.Owner!=viewer&&view.Trade is null&&
                ImGui.Button("Make trade offer")){guildOfferGold=0;guildOfferDeeds.Clear();ImGui.OpenPopup("Offer a trade##guild");}
        }
        else ImGui.TextWrapped(selected.Name switch
        {
            "Guild Gate"=>"Collect 200 gold when you land here or pass it.",
            "Fae Ring"=>"Third consecutive doubles or certain cards send you here for three turns.",
            "Guild Favor" or "Road Encounter"=>"Draw an encounter card.",
            "Tide Tax" or "Toll House"=>"Pay 40 gold to the treasury.",
            "Market Levy"=>"Pay 60 gold to the treasury.",
            _ when selected.Name.Contains("Passage")||selected.Name=="South Arcade"=>"Connects the inner and outer routes.",
            _=>"Landing here has no fee."
        });
        if(ImGui.CollapsingHeader("My holdings"))
        {
            ImGui.Checkbox("Highlight my properties",ref guildShowHoldings);
            for(int id=0;id<view.Deeds.Length;id++)
            {
                if(viewer<0||view.Deeds[id].Owner!=viewer)continue;
                ImGui.PushID(id);
                if(ImGui.Selectable($"{BoardGame.GuildSpaces[id].Name} · {view.Deeds[id].Rent} rent"))guildSelected=id;
                if(canAct&&(view.Phase is "roll" or "manage" or "debt"))DrawGuildAssetActions(view,id,viewer,act);
                ImGui.PopID();
            }
        }
        if(view.Trade is { } offer)
        {
            if(offer.Buyer==viewer&&ImGui.Button("Withdraw trade offer"))act(new("withdraw"));
            if(offer.Seller==viewer&&ImGui.Button("Review trade offer"))ImGui.OpenPopup("Incoming trade##guild");
        }
        AccentText("GUILD CONTRACTS");
        foreach(string contract in view.Contracts)ImGui.TextWrapped(contract);
        if(ImGui.CollapsingHeader("Table activity"))
            foreach(string entry in view.Feed.Reverse())ImGui.TextWrapped(entry);
        DrawGuildTrade(state,view,viewer,waiting,player,act);
    }

    private static void DrawGuildAssetActions(GuildView view,int id,int viewer,Action<BoardMove> act)
    {
        var deed=view.Deeds[id];
        string district=BoardGame.GuildSpaces[id].District;
        var group=Enumerable.Range(0,view.Deeds.Length).Where(i=>BoardGame.GuildSpaces[i].District==district)
            .Select(i=>view.Deeds[i]).ToArray();
        int cost=id<44?55:75;
        if(view.Phase!="debt"&&deed.Level<5&&group.All(d=>d.Owner==viewer&&!d.Pledged&&d.Level>=deed.Level)&&
            view.Gold[viewer]>=cost*(deed.Level==4?2:1)&&ImGui.SmallButton(deed.Level==4?$"Build Guildhall · {cost*2}":$"Renovate · {cost}"))
            act(new("build",id));
        if(deed.Level>0&&deed.Level==group.Max(d=>d.Level)&&ImGui.SmallButton("Sell improvement"))act(new("sell",id));
        int pledge=BoardGame.GuildSpaces[id].Price/2;
        if(!deed.Pledged&&group.All(d=>d.Level==0)&&ImGui.SmallButton($"Pledge · +{pledge}"))act(new("pledge",id));
        int redeem=(pledge*11+9)/10;
        if(deed.Pledged&&view.Gold[viewer]>=redeem&&ImGui.SmallButton($"Redeem · {redeem}"))act(new("redeem",id));
    }

    private void DrawGuildActions(BoardGameView state,GuildView view,int viewer,bool canAct,Func<int,string> player,Action<BoardMove> act)
    {
        ImGui.BeginDisabled(!canAct);
        switch(view.Phase)
        {
            case "route":
                for(int i=0;i<view.Routes.Length;i++)
                {
                    var route=view.Routes[i];
                    int end=route[^1],gate=route.Count(id=>id==0)*200;
                    if(ImGui.Selectable($"{BoardGame.GuildSpaces[end].Name} · {route.Length} moves · +{gate} gate gold##route-{i}",guildRoute==i))guildRoute=i;
                }
                if(CyanButton("Take highlighted route"))act(new("route",guildRoute));
                break;
            case "buy":
                var land=BoardGame.GuildSpaces[view.Position[state.Turn]];
                ImGui.TextUnformatted(land.Name);
                ImGui.BeginDisabled(view.Gold[view.Actor]<land.Price);
                if(CyanButton($"Buy · {land.Price} gold"))act(new("buy"));
                ImGui.EndDisabled();
                ImGui.SameLine();
                if(ImGui.Button("Start auction"))act(new("auction"));
                break;
            case "auction":
                ImGui.TextWrapped(view.AuctionLeader<0?"Opening bid from 10 gold":$"{player(view.AuctionLeader)} leads at {view.AuctionHigh} gold");
                guildBid=Math.Max(guildBid,view.AuctionHigh+10);
                ImGui.SetNextItemWidth(98);
                ImGui.InputInt("Gold##guild-bid",ref guildBid);
                ImGui.BeginDisabled(guildBid<view.AuctionHigh+10||guildBid>view.Gold[view.Actor]);
                if(CyanButton("Bid"))act(new("bid",guildBid));
                ImGui.EndDisabled();
                ImGui.SameLine();
                if(ImGui.Button("Pass auction"))act(new("pass-bid"));
                break;
            case "draw":
                if(CyanButton("Draw encounter card"))act(new("draw"));
                break;
            case "card":
                ImGui.TextWrapped(view.Encounter??"Encounter card");
                string detail=view.Encounter switch
                {
                    "Masterwright Test"=>"Take 65 gold or roll for 150 gold on 4–6 and 40 gold otherwise.",
                    "Broken Wagon"=>"Pay 20 gold or roll for a free repair on 4–6. Failure costs 45 gold.",
                    "Escape the Fae"=>"Keep a card to leave the Fae Ring.",
                    "A Fae Invitation"=>"Go to the Fae Ring for three turns.",
                    "Festival Commission"=>"Collect 120 gold.",
                    "Lost Courier"=>"Collect 65 gold.",
                    _=>"Pay 35 gold."
                };
                ImGui.TextWrapped(detail);
                if(CyanButton("Resolve card"))act(new("resolve"));
                if(view.Encounter is "Masterwright Test" or "Broken Wagon")
                {ImGui.SameLine();if(ImGui.Button("Roll for outcome"))act(new("risk"));}
                break;
            case "debt":
                ImGui.TextWrapped($"You owe {view.Debt} gold. Sell improvements or pledge deeds under My holdings.");
                ImGui.BeginDisabled(view.Gold[view.Actor]<view.Debt);
                if(CyanButton("Pay debt"))act(new("pay-debt"));
                ImGui.EndDisabled();
                if(ImGui.Button("Declare bankruptcy"))act(new("bankrupt"));
                break;
            case "fae":
                ImGui.TextWrapped($"Fae Ring · {view.Detained[view.Actor]} turns left");
                if(ImGui.Button("Wait one turn"))act(new("wait-fae"));
                if(view.Gold[view.Actor]>=500&&ImGui.Button("Pay 500 gold"))act(new("pay-fae"));
                if(view.EscapeCards[view.Actor]>0&&CyanButton("Escape the Fae"))act(new("escape-fae"));
                break;
            case "manage":
                if(CyanButton(view.Doubles>0?"Roll again · doubles":"End turn"))act(new("end"));
                break;
        }
        ImGui.EndDisabled();
    }

    private void DrawGuildTrade(BoardGameView state,GuildView view,int viewer,bool waiting,Func<int,string> player,Action<BoardMove> act)
    {
        if(state.Finished||viewer<0){openGuildOffer=false;return;}
        if(openGuildOffer&&!waiting){openGuildOffer=false;guildOfferGold=0;guildOfferDeeds.Clear();ImGui.OpenPopup("Offer a trade##guild");}
        if(view.Trade is { } pending&&pending.Seller==viewer&&displayedGuildOffer!=pending.Id)
        {displayedGuildOffer=pending.Id;ImGui.OpenPopup("Incoming trade##guild");}
        if(view.Trade is null)displayedGuildOffer=0;
        if(ImGui.BeginPopup("Incoming trade##guild"))
        {
            if(view.Trade is not { } offer||offer.Seller!=viewer)ImGui.CloseCurrentPopup();
            else
            {
                DisplayHeading($"Offer from {player(offer.Buyer)}");
                ImGui.TextWrapped($"You give {BoardGame.GuildSpaces[offer.Target].Name}.");
                ImGui.TextWrapped($"You receive {offer.Gold} gold{string.Concat(offer.Deeds.Select(id=>$" · {BoardGame.GuildSpaces[id].Name}"))}.");
                ImGui.BeginDisabled(waiting);
                if(CyanButton("Accept offer")){act(new("accept"));ImGui.CloseCurrentPopup();}
                ImGui.SameLine();
                if(ImGui.Button("Decline offer")){act(new("decline"));ImGui.CloseCurrentPopup();}
                ImGui.EndDisabled();
            }
            ImGui.EndPopup();
        }
        if(ImGui.BeginPopup("Offer a trade##guild"))
        {
            var target=view.Deeds[guildSelected];
            DisplayHeading(BoardGame.GuildSpaces[guildSelected].Name);
            ImGui.InputInt("Gold offered",ref guildOfferGold);
            for(int i=0;i<view.Deeds.Length;i++)
            {
                if(!GuildTradeable(view,i,viewer))continue;
                bool include=guildOfferDeeds.Contains(i);
                if(ImGui.Checkbox($"{BoardGame.GuildSpaces[i].Name}##offer-{i}",ref include))
                {if(include)guildOfferDeeds.Add(i);else guildOfferDeeds.Remove(i);}
            }
            ImGui.BeginDisabled(waiting||!GuildTradeable(view,guildSelected,target.Owner)||target.Owner==viewer||
                guildOfferGold<0||guildOfferGold>view.Gold[viewer]||guildOfferGold==0&&guildOfferDeeds.Count==0);
            if(CyanButton("Send offer"))
            {
                act(new("offer",Trade:new(viewer,target.Owner,guildSelected,guildOfferGold,[..guildOfferDeeds])));
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            if(ImGui.Button("Cancel"))ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
    }

    private static bool GuildTradeable(GuildView view,int id,int owner)
        =>owner>=0&&view.Deeds[id].Owner==owner&&!view.Deeds[id].Pledged&&
          Enumerable.Range(0,view.Deeds.Length).Where(i=>BoardGame.GuildSpaces[i].District==BoardGame.GuildSpaces[id].District)
            .All(i=>view.Deeds[i].Level==0);
}
