using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private bool showTournaments, confirmCancel;
    private int eventSize=4;
    private Elimination eventFormat;
    private MatchOptions eventOptions=new(Break:BreakChoice.Random,AimGuide:GuideMode.Limited);
    private string eventTitle="After Hours Cup", eventError="";
    private string? activeBracket;
    private TournamentListing[] eventList=[];
    private TournamentView? bracket;
    private Task<TournamentListing[]>? eventListLoad;
    private Task<TournamentView>? bracketLoad;
    private Task<TournamentTicket>? eventEntry;
    private Task? eventCancel;
    private string? eventRequestRoot, bracketRequestRoot, bracketRequestCode;
    private string? eventDirectoryRoot;
    private long bracketRefresh;

    private static bool SameRelay(string left,string right)=>string.Equals(left.TrimEnd('/'),right.TrimEnd('/'),StringComparison.OrdinalIgnoreCase);
    private TournamentTicket? EventTicket(string code)=>settings.TournamentAccess
        ?.FirstOrDefault(x=>x.Ticket.Code==code&&SameRelay(x.Relay,LobbyUrl))?.Ticket;
    private void OpenTournamentWindow()
    {
        showTournaments=true;
        if(string.IsNullOrWhiteSpace(guestName)) guestName=characterLabel();
        if(eventDirectoryRoot!=LobbyUrl) { activeBracket=null; bracket=null; eventList=[]; eventError=""; }
        eventDirectoryRoot=LobbyUrl;
        eventListLoad=lobby.Tournaments(LobbyUrl);
        bracketRefresh=0;
    }
    private void DrawTournaments(float unit,Vector2 view)
    {
        if(!showTournaments) return;
        ImGui.SetNextWindowSize(Vector2.Min(new Vector2(880,670)*unit,view*.94f),ImGuiCond.FirstUseEver);
        bool shown=ImGui.Begin("After Hours · Tournaments###PoolsharkTournaments",ref showTournaments);
        try
        {
            if(!shown) return;
            if(eventDirectoryRoot!=LobbyUrl)
            {
                eventDirectoryRoot=LobbyUrl; activeBracket=null; bracket=null; eventList=[]; eventError="";
                eventListLoad=lobby.Tournaments(LobbyUrl);
            }
            PollEvents();
            DisplayHeading("AFTER HOURS  /  TOURNAMENTS");
            if(ImGui.Button("Refresh tournaments")) eventListLoad=lobby.Tournaments(LobbyUrl);
            if(eventError.Length>0) ImGui.TextWrapped(eventError);
            ImGui.SetNextItemWidth(250*unit);
            ImGui.InputText("Guest display name##tournament",ref guestName,96);
            if(ImGui.CollapsingHeader("Set up a tournament"))
            {
                ImGui.SetNextItemWidth(250*unit);
                ImGui.InputText("Tournament name",ref eventTitle,80);
                PickCompetitionGame(ref eventOptions,true);
                if(eventOptions.Poker is not null)
                {
                    ImGui.SliderInt("Entrants",ref eventSize,2,50);
                    ImGui.TextDisabled($"Freezeout · 2,000 chips each · final table at {eventOptions.Variant.Limit()}");
                }
                else
                {
                if(eventSize is not (4 or 8 or 16))eventSize=4;
                if(ImGui.RadioButton("4 players",eventSize==4)) eventSize=4;
                ImGui.SameLine();
                if(ImGui.RadioButton("8 players",eventSize==8)) eventSize=8;
                ImGui.SameLine();
                if(ImGui.RadioButton("16 players",eventSize==16)) eventSize=16;
                if(ImGui.RadioButton("Single elimination",eventFormat==Elimination.Single)) eventFormat=Elimination.Single;
                ImGui.SameLine();
                if(ImGui.RadioButton("Double elimination",eventFormat==Elimination.Double)) eventFormat=Elimination.Double;
                ImGui.TextDisabled(eventOptions.Bowling is not null?"Head-to-head · ten frames · random first bowler · ties replayed":eventOptions.Darts is null?"Singles · one rack per match · random break · starts when full":
                    "Singles · one leg per match · random starter · starts when full");
                }
                if(eventOptions.PartyPool)ImGui.TextDisabled("For pool tournaments, choose 8-ball, 9-ball or 10-ball.");
                ImGui.BeginDisabled(eventOptions.PartyPool||eventEntry is not null||string.IsNullOrWhiteSpace(guestName)||string.IsNullOrWhiteSpace(eventTitle));
                if(ImGui.Button("Open registration")) EnterEvent(null);
                ImGui.EndDisabled();
            }
            if(eventList.Length==0) ImGui.TextDisabled("No tournaments listed.");
            ImGui.Separator();
            if(ImGui.BeginChild("##eventDirectory",new(Math.Max(120*unit,ImGui.GetContentRegionAvail().X*.30f),0),true))
            {
                foreach(var item in eventList)
                {
                    ImGui.PushID(item.Code);
                    if(ImGui.Selectable("##event",activeBracket==item.Code,ImGuiSelectableFlags.None,new(0,ImGui.GetTextLineHeightWithSpacing()*2.3f)))
                    { activeBracket=item.Code; bracket=null; bracketRefresh=0; confirmCancel=false; }
                    var p=ImGui.GetItemRectMin()+new Vector2(5*unit,2*unit);
                    var dl=ImGui.GetWindowDrawList();
                    dl.PushClipRect(p,ImGui.GetItemRectMax(),true);
                    dl.AddText(p,CircuitCyan,item.Title);
                    dl.AddText(p+new Vector2(0,ImGui.GetTextLineHeightWithSpacing()),CircuitMuted,item.Finished?"Complete":
                        item.Started?$"{item.Game} · In play":$"{item.Entrants}/{item.Size} registered");
                    dl.PopClipRect();
                    ImGui.PopID();
                }
            }
            ImGui.EndChild();
            ImGui.SameLine();
            if(ImGui.BeginChild("##eventBracket",new(0,0),true))
            {
                if(bracket is { } b) DrawBracket(b);
                else ImGui.TextDisabled(activeBracket is null?"Select a tournament to see its bracket.":"Loading bracket…");
            }
            ImGui.EndChild();
        }
        finally { ImGui.End(); }
    }
    private void PollEvents()
    {
        if(eventListLoad is {IsCompleted:true} list)
        {
            eventListLoad=null;
            try { eventList=list.GetAwaiter().GetResult(); }
            catch(Exception e) { eventError=e.Message; }
        }
        if(eventEntry is {IsCompleted:true} entry)
        {
            eventEntry=null;
            try
            {
                var ticket=entry.GetAwaiter().GetResult();
                var saved=settings.TournamentAccess??=[];
                saved.RemoveAll(x=>x.Ticket.Code==ticket.Code&&SameRelay(x.Relay,eventRequestRoot!));
                saved.Insert(0,new(eventRequestRoot!,ticket));
                if(saved.Count>16) saved.RemoveRange(16,saved.Count-16);
                saveSettings();
                if(eventRequestRoot==LobbyUrl)
                {
                    activeBracket=ticket.Code; bracket=null; bracketRefresh=0;
                    eventListLoad=lobby.Tournaments(LobbyUrl);
                    eventError="";
                }
            }
            catch(Exception e) { eventError=e.Message; }
        }
        if(eventCancel is {IsCompleted:true} cancel)
        {
            eventCancel=null;
            try { cancel.GetAwaiter().GetResult(); bracketRefresh=0; confirmCancel=false; eventListLoad=lobby.Tournaments(LobbyUrl); }
            catch(Exception e) { eventError=e.Message; }
        }
        if(bracketLoad is {IsCompleted:true} finished)
        {
            bracketLoad=null;
            try
            {
                var result=finished.GetAwaiter().GetResult();
                if(bracketRequestRoot==LobbyUrl&&bracketRequestCode==activeBracket) { bracket=result; eventError=""; }
            }
            catch(Exception e) { if(bracketRequestRoot==LobbyUrl&&bracketRequestCode==activeBracket) eventError=e.Message; }
        }
        long now=Environment.TickCount64;
        if(bracketLoad is null&&activeBracket is { } code&&now>=bracketRefresh)
        {
            bracketRefresh=now+12000;
            bracketRequestRoot=LobbyUrl; bracketRequestCode=code;
            bracketLoad=lobby.Tournament(LobbyUrl,code,EventTicket(code)?.Token);
        }
    }
    private void EnterEvent(string? code)
    {
        eventRequestRoot=LobbyUrl;
        eventEntry=lobby.EnterTournament(LobbyUrl,code,new(guestName.Trim(),eventTitle.Trim(),eventSize,eventFormat,
            code is null?eventOptions:default,SupportsPool26:true));
    }
    private void DrawBracket(TournamentView b)
    {
        var e=b.Summary;
        var ticket=EventTicket(e.Code);
        AccentText(e.Title);
        ImGui.TextWrapped($"{e.Game}  ·  {e.Size} players  ·  {(e.Poker?"Freezeout":$"{e.Format} elimination")}");
        if(b.Cancelled) { ImGui.TextDisabled("Tournament cancelled."); return; }
        if(b.Champion is { } champion) AccentText($"CHAMPION  /  {champion}");
        if(!e.Started)
        {
            ImGui.TextWrapped($"{e.Entrants}/{e.Size} registered. The bracket is drawn at random when full.");
            foreach(var player in b.Players) ImGui.TextUnformatted(player);
            ImGui.BeginDisabled(ticket is not null||eventEntry is not null||string.IsNullOrWhiteSpace(guestName));
            if(ImGui.Button(ticket is null?"Join tournament":"Registered")) EnterEvent(e.Code);
            ImGui.EndDisabled();
        }
        if(b.Seat is { } reserved)
        {
            bool atTable=SameRelay(url,LobbyUrl)&&room==reserved.Code&&online.Connected&&online.Seat==reserved.Seat;
            ImGui.BeginDisabled(atTable||online.Connecting||game.Active&&!onlineMode);
            if(ImGui.Button(atTable?"At your assigned table":"Take your assigned seat"))
            {
                onlineMode=true; showConnect=false;
                ConnectSeat(new(LobbyUrl,reserved.Code,reserved.Token,reserved.Seat),true);
            }
            ImGui.EndDisabled();
        }
        else if(e.Started&&!e.Finished&&ticket is not null) ImGui.TextDisabled("Waiting for your next assignment.");
        if(ticket?.Organizer==true&&!e.Finished)
        {
            if(ImGui.SmallButton(confirmCancel?"Confirm cancel tournament":"Cancel tournament"))
            {
                if(!confirmCancel) confirmCancel=true;
                else if(eventCancel is null) eventCancel=lobby.CancelTournament(LobbyUrl,ticket);
            }
            if(confirmCancel) { ImGui.SameLine(); if(ImGui.SmallButton("Keep tournament")) confirmCancel=false; }
        }
        foreach(var match in b.Matches)
        {
            ImGui.PushID(match.Number);
            ImGui.Separator();
            AccentText($"M{match.Number}  /  {match.Label}");
            ImGui.TextWrapped(e.Poker?$"{match.Left}  ·  {match.Right}":$"{match.Left}   vs   {match.Right}");
            if(match.Winner is { } winner) ImGui.TextWrapped($"Winner  ·  {winner}");
            else if(match.Table is { } code)
            {
                ImGui.BeginDisabled(joining is not null||online.Connecting||game.Active&&!onlineMode||string.IsNullOrWhiteSpace(guestName)||
                    SameRelay(url,LobbyUrl)&&room==code&&online.Connected||b.Seat?.Code==code);
                if(ImGui.SmallButton("Watch match"))
                {
                    onlineMode=true; pendingUrl=LobbyUrl; lobbyStatus="Joining tournament table…";
                    joining=lobby.Enter(LobbyUrl,code,new(guestName.Trim(),Spectate:true,Cue:settings.Cue));
                }
                ImGui.EndDisabled();
            }
            else ImGui.TextDisabled("Awaiting players or table");
            ImGui.PopID();
        }
    }
}
