using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private const string DefaultRelay="wss://poolshark-relay.kaerlath.workers.dev";
    private string LobbyUrl=>string.IsNullOrWhiteSpace(settings.CustomRelay)?DefaultRelay:settings.CustomRelay;
    private bool lobbyAvailable, reopenCreate;
    private string relayDraft="", relayError="", privateCode="", privateToken="", privateError="";
    private bool LobbyBusy=>joining is not null||online.Connecting;

    private void RefreshLobby()
    {
        if(refreshing is not null) return;
        lobbyStatus="";
        refreshing=lobby.List(LobbyUrl);
    }
    private static bool CyanButton(string label)
    {
        ImGui.PushStyleColor(ImGuiCol.Button,CircuitCyan);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered,0xfffff5c8);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive,0xffe6c67e);
        ImGui.PushStyleColor(ImGuiCol.Text,CircuitInk);
        try { return ImGui.Button(label); }
        finally { ImGui.PopStyleColor(4); }
    }
    private void DrawLobby(float unit)
    {
        if(!lobbyOpened)
        {
            lobbyOpened=true;
            if(string.IsNullOrWhiteSpace(guestName)) guestName=characterLabel();
            RefreshLobby();
        }
        ImGui.Separator();
        AccentText("AFTER HOURS   /   ONLINE PLAY");
        ImGui.SameLine(0,18*unit);
        ImGui.TextDisabled(refreshing is not null?"Refreshing…":lobbyAvailable?"Relay online":"Relay not verified");
        DisplayHeading("Tables Tonight");
        ImGui.SameLine(0,18*unit);
        if(ImGui.Button("Private tables")) { privateToken=privateError=""; ImGui.OpenPopup("Join a private table"); }
        ImGui.SameLine();
        if(CyanButton("+ Create table")) ImGui.OpenPopup("Create a public table");
        DrawLobbyPopups(unit);

        if(seats.Latest is { } seat)
        {
            ImGui.PushStyleColor(ImGuiCol.ChildBg,0xff302526);
            if(ImGui.BeginChild("##reservedSeat",new(0,ImGui.GetFrameHeightWithSpacing()+12*unit),true))
            {
                ImGui.TextColored(Gold,"Reserved seat");
                ImGui.SameLine();
                ImGui.BeginDisabled(LobbyBusy);
                if(ImGui.SmallButton("Reconnect to seat")) ConnectSeat(seat,true);
                ImGui.EndDisabled();
                var name=SameRelay(seat.Url,LobbyUrl)?listings.FirstOrDefault(t=>t.Code==seat.Table)?.Title:null;
                if(!string.IsNullOrEmpty(name)&&ImGui.GetContentRegionAvail().X>350*unit)
                {
                    ImGui.SameLine();
                    ImGui.TextUnformatted($"{name} · Player {seat.Seat+1}");
                }
                if(ImGui.IsItemHovered()) ImGui.SetTooltip($"Player {seat.Seat+1} · {name??seat.Table}");
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
        }
        if(lobbyStatus.Length!=0) ImGui.TextWrapped(lobbyStatus);

        var avail=ImGui.GetContentRegionAvail();
        bool columns=avail.X>=590*unit;
        float space=ImGui.GetFrameHeightWithSpacing()+8*unit;
        float body=Math.Max(100*unit,avail.Y-space);
        float listHeight=columns?body:Math.Clamp(body*.40f,100*unit,180*unit);
        if(!listings.Any(t=>t.Code==selectedPublicTable)) selectedPublicTable=listings.FirstOrDefault()?.Code;
        ImGui.PushStyleColor(ImGuiCol.ChildBg,CircuitPanel);
        if(ImGui.BeginChild("##listing",new(columns?avail.X*.48f:0,listHeight),true))
        {
            AccentText("PUBLIC TABLES");
            ImGui.SameLine();
            ImGui.BeginDisabled(refreshing is not null||LobbyBusy);
            if(ImGui.SmallButton("Refresh")) RefreshLobby();
            ImGui.EndDisabled();
            ImGui.Separator();
            if(listings.Length==0) ImGui.TextWrapped(refreshing is not null?"Loading public tables…":"No public tables found.");
            foreach(var entry in listings) DrawRoomRow(entry,unit);
        }
        ImGui.EndChild();
        if(columns) ImGui.SameLine();
        if(ImGui.BeginChild("##roomInspection",new(0,columns?body:Math.Max(115*unit,body-listHeight-ImGui.GetStyle().ItemSpacing.Y)),true))
        {
            var chosen=listings.FirstOrDefault(t=>t.Code==selectedPublicTable);
            if(chosen is null) { AccentText("SELECTED TABLE"); ImGui.TextWrapped("Pick a public table to see its rules and take a seat."); }
            else DrawRoomDetails(chosen,unit);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
        if(ImGui.SmallButton("Connection settings"))
        {
            relayDraft=settings.CustomRelay??""; relayError="";
            ImGui.OpenPopup("Relay connection settings");
        }
        ImGui.SameLine(0,10*unit);
        if(ImGui.SmallButton("Display name")) ImGui.OpenPopup("Lobby display name");
        if(!string.IsNullOrWhiteSpace(guestName)&&ImGui.GetContentRegionAvail().X>400*unit)
        { ImGui.SameLine(); ImGui.TextUnformatted("Playing as "+guestName); }
        DrawLobbySettings(unit);
    }
    private void DrawRoomRow(LobbyTable entry,float unit)
    {
        ImGui.PushID(entry.Code);
        if(ImGui.Selectable("##room",entry.Code==selectedPublicTable,ImGuiSelectableFlags.None,new(0,ImGui.GetTextLineHeightWithSpacing()*2.6f)))
            selectedPublicTable=entry.Code;
        var min=ImGui.GetItemRectMin()+new Vector2(6*unit,4*unit);
        var max=ImGui.GetItemRectMax()-new Vector2(6*unit,0);
        var dl=ImGui.GetWindowDrawList();
        bool reserved=seats.Find(LobbyUrl,entry.Code) is not null;
        bool available=!entry.Tournament&&entry.Seats<entry.Options.SeatsRequired;
        string status=reserved?"Your seat":available?$"{entry.Options.SeatsRequired-entry.Seats} open":"Watch only";
        float statusX=max.X-ImGui.CalcTextSize(status).X;
        dl.PushClipRect(min,new(Math.Max(min.X,statusX-8*unit),max.Y),true);
        dl.AddText(min,0xfff8eddf,entry.Title);
        dl.PopClipRect();
        dl.PushClipRect(min,max,true);
        dl.AddText(new(statusX,min.Y),reserved?Gold:available?Mint:CircuitMuted,status);
        dl.AddText(min+new Vector2(0,ImGui.GetTextLineHeightWithSpacing()),CircuitMuted,
            $"{entry.Options.GameLabel} · {(entry.Tournament?"Tournament":entry.Options.FormatLabel)} · {entry.Seats}/{entry.Options.SeatsRequired} seated · {entry.Viewers} watching");
        dl.PopClipRect();
        if(ImGui.IsItemHovered()) ImGui.SetTooltip(entry.Title);
        ImGui.PopID();
    }
    private void DrawRoomDetails(LobbyTable table,float unit)
    {
        ImGui.TextDisabled("SELECTED TABLE");
        AccentText(table.Title);
        var o=table.Options;
        ImGui.TextWrapped($"{o.GameLabel} · {(table.Tournament?"Tournament":o.WinnerStays?"Winner stays":o.FormatLabel)} · {o.SkillLabel}");
        ImGui.TextWrapped(o.Darts is DartDistance d?$"{d} · {DartFlick.Metres(d):0.00} m":
            $"{StyleName(o.Table)} · Guides: {o.EffectiveGuide} · {(o.ShotClockSeconds>0?"60s clock":"Untimed")}");
        ImGui.TextWrapped($"{table.Seats}/{o.SeatsRequired} seated · {table.Viewers} watching");
        ImGui.BeginDisabled(LobbyBusy);
        bool playerAction=false;
        if(seats.Find(LobbyUrl,table.Code) is { } saved)
        {
            if(CyanButton("Reconnect to seat")) ConnectSeat(saved,true);
            playerAction=true;
        }
        else if(!table.Tournament&&table.Seats<o.SeatsRequired)
        {
            ImGui.BeginDisabled(string.IsNullOrWhiteSpace(guestName));
            if(o.TeamPlay)
            {
                for(int i=0;i<2;i++)
                {
                    if(table.TeamSeats?.ElementAtOrDefault(i)>=o.SeatsRequired/2) continue;
                    if(playerAction) ImGui.SameLine();
                    if(CyanButton($"Join Team {i+1}")) OpenPublicTable(table,false,i);
                    playerAction=true;
                }
            }
            else
            {
                if(CyanButton("Join as player")) OpenPublicTable(table,false);
                playerAction=true;
            }
            ImGui.EndDisabled();
        }
        if(playerAction&&ImGui.GetContentRegionAvail().X>285*unit) ImGui.SameLine();
        ImGui.BeginDisabled(string.IsNullOrWhiteSpace(guestName));
        if(playerAction?ImGui.Button("Watch table"):CyanButton("Watch table")) OpenPublicTable(table,true);
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        if(o.Darts is null&&o.Bowling is null&&o.Poker is null) DrawTablePreview(table.Options.Table,unit);
    }
    private void OpenPublicTable(LobbyTable? table,bool watch=false,int? team=null)
    {
        if(watch&&table is not null&&watchTickets.FirstOrDefault(t=>SameRelay(t.Url,LobbyUrl)&&t.Table==table.Code) is { } known)
        { ConnectSeat(known,true); return; }
        pendingUrl=LobbyUrl; lobbyStatus=table is null?"Creating table…":"Joining table…";
        joining=lobby.Enter(pendingUrl,table?.Code,new(guestName.Trim(),table is null?title.Trim():null,
            Spectate:watch,Options:createOptions,Cue:settings.Cue,Team:team,SupportsRotation:true));
    }
    private void DrawLobbyPopups(float unit)
    {
        if(reopenCreate&&!collections) { reopenCreate=false; ImGui.OpenPopup("Create a public table"); }
        if(ImGui.BeginPopup("Create a public table"))
        {
            AccentText("CREATE A PUBLIC TABLE");
            ImGui.SetNextItemWidth(240*unit);
            ImGui.InputText("Display name",ref guestName,96);
            ImGui.SetNextItemWidth(240*unit);
            ImGui.InputText("Table name",ref title,80);
            PickCompetitionGame(ref createOptions);
            var doubles=createOptions.Doubles;
            if(createOptions.Darts is null&&createOptions.Bowling is null&&createOptions.Poker is null&&ImGui.Checkbox("Scotch doubles (2 vs 2)",ref doubles))
                createOptions=createOptions with {Doubles=doubles,WinnerStays=!doubles&&createOptions.WinnerStays};
            if(!doubles&&createOptions.Poker is null&&createOptions.Bowling is null&&createOptions.Darts is null)
            {
                var rotation=createOptions.WinnerStays;
                if(ImGui.Checkbox("Winner stays",ref rotation)) createOptions=createOptions with {WinnerStays=rotation};
                if(ImGui.IsItemHovered()) ImGui.SetTooltip("A queued spectator takes the losing seat after the rack. Scores follow players, not seats.");
            }
            if(createOptions.Bowling is null&&createOptions.Poker is null) PickBreaker(ref createOptions,createOptions.Doubles);
            if(createOptions.Darts is null&&createOptions.Bowling is null&&createOptions.Poker is null&&ImGui.Button("Choose table · "+StyleName(createOptions.Table)))
            { OpenCollection(1,TableDestination.Public); reopenCreate=true; ImGui.CloseCurrentPopup(); }
            ImGui.BeginDisabled(LobbyBusy||string.IsNullOrWhiteSpace(guestName)||string.IsNullOrWhiteSpace(title));
            if(CyanButton("Create public table")) { OpenPublicTable(null); ImGui.CloseCurrentPopup(); }
            ImGui.EndDisabled();
            ImGui.SameLine();
            if(ImGui.Button("Cancel##create")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
        if(ImGui.BeginPopup("Join a private table"))
        {
            AccentText("JOIN A PRIVATE TABLE");
            ImGui.TextUnformatted("Enter the table code and access token from your host.");
            ImGui.SetNextItemWidth(235*unit);
            ImGui.InputText("Table code",ref privateCode,32);
            ImGui.SetNextItemWidth(235*unit);
            ImGui.InputText("Access token",ref privateToken,80,ImGuiInputTextFlags.Password);
            if(privateError.Length>0) ImGui.TextUnformatted(privateError);
            ImGui.BeginDisabled(LobbyBusy);
            if(CyanButton("Join private table"))
            {
                string code=privateCode.Trim().ToLowerInvariant(), access=privateToken.Trim();
                if(code.Length!=16||!code.All(Uri.IsHexDigit)||access.Length!=48||!access.All(Uri.IsHexDigit))
                    privateError="Enter a valid table code and access token.";
                else
                {
                    privateToken=""; ConnectSeat(new(LobbyUrl,code,access.ToLowerInvariant(),-2),true);
                    ImGui.CloseCurrentPopup();
                }
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            if(ImGui.Button("Cancel##private")) { privateToken=""; ImGui.CloseCurrentPopup(); }
            ImGui.EndPopup();
        }
    }
    private void DrawLobbySettings(float unit)
    {
        if(ImGui.BeginPopup("Relay connection settings"))
        {
            AccentText("CONNECTION SETTINGS");
            ImGui.TextUnformatted("Leave blank to use the default Poolshark relay.");
            ImGui.SetNextItemWidth(280*unit);
            ImGui.InputText("Custom relay address",ref relayDraft,256);
            if(relayError.Length>0) ImGui.TextUnformatted(relayError);
            ImGui.BeginDisabled(LobbyBusy||refreshing is not null);
            if(CyanButton("Apply relay settings"))
            {
                var value=relayDraft.Trim().TrimEnd('/');
                if(value.Length>0&&!LobbyClient.ValidRelay(value)) relayError="Use a wss:// address or a local ws:// relay.";
                else
                {
                    settings.CustomRelay=value; saveSettings();
                    listings=[]; selectedPublicTable=null; lobbyAvailable=false;
                    RefreshLobby(); ImGui.CloseCurrentPopup();
                }
            }
            ImGui.EndDisabled();
            ImGui.SameLine();
            if(ImGui.Button("Cancel##relay")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
        if(ImGui.BeginPopup("Lobby display name"))
        {
            ImGui.SetNextItemWidth(260*unit);
            ImGui.InputText("Guest display name",ref guestName,96);
            if(ImGui.Button("Done")) ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
    }
}
