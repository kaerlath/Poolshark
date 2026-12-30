using System.Numerics;
using Poolshark.Core;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.GameFonts;
using Dalamud.Interface.ManagedFontAtlas;

namespace Poolshark;

internal sealed class PoolFonts : IDisposable
{
    public IFontHandle? GemRank { get; }
    public IFontHandle? GemCorner { get; }
    public IFontHandle? Banner { get; }
    public IFontHandle? Body { get; }
    public IFontHandle? Display { get; }
    public IFontHandle? Heading { get; }
    public IFontHandle? Readable { get; }

    public PoolFonts(IUiBuilder ui,string root)
    {
        // Bake only the eleven rank glyphs at card resolution, without the language fallback sets.
        GemRank=Load("Oxanium-SemiBold.ttf",112f,ranks:true);
        GemCorner=Load("Oxanium-SemiBold.ttf",40f,ranks:true);
        Banner=Load("Oxanium-SemiBold.ttf",UiBuilder.DefaultFontSizePx*2.5f);
        Body=Load("SpaceGrotesk-Regular.ttf",UiBuilder.DefaultFontSizePx,true);
        Display=Load("Oxanium-SemiBold.ttf",UiBuilder.DefaultFontSizePx);
        Heading=Load("Oxanium-SemiBold.ttf",UiBuilder.DefaultFontSizePx*1.26f);
        Readable=Load("SpaceGrotesk-Regular.ttf",UiBuilder.DefaultFontSizePx*1.16f,true);
        IFontHandle? Load(string file,float size,bool gameText=false,bool ranks=false)
        {
            var path=Path.Combine(root,"Fonts",file);
            if(!File.Exists(path)) return null;
            return ui.FontAtlas.NewDelegateFontHandle(step=>step.OnPreBuild(toolkit=>
            {
                var config=new SafeFontConfig { SizePx=size, GlyphRanges=[0x0020,0x024f,0x2000,0x206f,0] };
                if(ranks){
                    config.GlyphRanges=[0x0020,0x0020,0x002b,0x002b,0x0030,0x0039,0x003f,0x003f,0];
                    toolkit.Font=toolkit.AddFontFromFile(path,config);
                    return;
                }
                config.MergeFont=toolkit.AddFontFromFile(path,config);
                toolkit.AddGameSymbol(config);
                toolkit.AttachExtraGlyphsForDalamudLanguage(config);
                if(gameText) toolkit.AddGameGlyphs(new GameFontStyle(GameFontFamily.Axis,size*0.75f),
                    [0x3000,0x30ff,0x3400,0x9fff,0xff00,0xffef,0],config.MergeFont);
                toolkit.Font=config.MergeFont;
            }));
        }
    }

    public void Dispose() { GemRank?.Dispose(); GemCorner?.Dispose(); Banner?.Dispose(); Readable?.Dispose(); Heading?.Dispose(); Display?.Dispose(); Body?.Dispose(); }
}

internal sealed partial class TableWindow
{
    private void DisplayHeading(string text)
    {
        using var scope=fonts.Heading?.Push();
        ImGui.TextColored(CircuitCyan,text);
    }
    private static bool DisplaySupports(string text)=>text.All(c=>c<=0x024f||c>=0x2000&&c<=0x206f);

    private bool NavTab(string label,bool selected,float unit)
    {
        using var face=fonts.Display?.Push();
        ImGui.PushStyleColor(ImGuiCol.Text,selected?CircuitCyan:0xffe6d9cb);
        ImGui.PushStyleColor(ImGuiCol.Button,selected?0xff423320:0xff211810);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered,0xff51402b);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive,0xff5c4930);
        try
        {
            bool pressed=ImGui.Button(label,new(0,ImGui.GetFrameHeight()+5*unit));
            if(selected)
            {
                var p=ImGui.GetItemRectMin(); var q=ImGui.GetItemRectMax();
                ImGui.GetWindowDrawList().AddLine(new(p.X+5*unit,q.Y-2*unit),new(q.X-5*unit,q.Y-2*unit),CircuitCyan,2*unit);
            }
            return pressed;
        }
        finally { ImGui.PopStyleColor(4); }
    }

    private bool UtilityButton(string label,float width,float unit)
    {
        using var face=fonts.Heading?.Push();
        return ImGui.Button(label,new Vector2(width*unit,36*unit));
    }

    private void DrawNavigation(float unit)
    {
        DisplayHeading("POOLSHARK  /  AFTER HOURS");
        ImGui.SameLine(0,14*unit);
        ImGui.TextDisabled(arcade?"GAME SELECT":appearanceMode?"APPEARANCES":boardMode?"BOARD GAMES":pokerMode?"POKER":bowlingMode?"BOWLING":dartsMode?"DARTS":onlineMode?$"ONLINE {Options.GameLabel}":matchMode?$"LOCAL {Options.GameLabel}":"9-FOOT TABLE");
        bool endAvailable=!dartsMode&&onlineMode&&OwnedTable is not null;
        float gap=ImGui.GetStyle().ItemSpacing.X;
        float utilitiesWidth=(endAvailable?320:196)*unit+(endAvailable?2:1)*gap;
        float right=ImGui.GetCursorScreenPos().X+ImGui.GetContentRegionAvail().X;
        float start=right-utilitiesWidth;
        if(start>=ImGui.GetItemRectMax().X+gap)
        {
            ImGui.SameLine();ImGui.SetCursorScreenPos(new Vector2(start,ImGui.GetCursorScreenPos().Y));
        }
        DrawSettings(unit);
        ImGui.SameLine();
        if(UtilityButton("Help",86,unit))help.Visible=true;
        if(endAvailable)
        {
            ImGui.SameLine();
            if(UtilityButton("End Table",124,unit))RequestEndTable();
        }
        bool main=!appearanceMode&&!collections&&!showTournaments&&!dartsMode&&!bowlingMode&&!pokerMode&&!boardMode;
        bool lockedMode=game.Active&&!onlineMode;
        bool first=true;
        bool Tab(string name,bool active,bool disabled=false)
        {
            if(arcade&&arcadeRoute!=name&&name is "Local Match" or "Practice" or "Darts" or "Bowling" or "Poker" or "Board Games" or "Card Games")return false;
            if(!first)
            {
                var end=ImGui.GetItemRectMax().X;
                float right=ImGui.GetCursorScreenPos().X+ImGui.GetContentRegionAvail().X;
                using (fonts.Display?.Push())
                    if(end+ImGui.CalcTextSize(name).X+2*ImGui.GetStyle().FramePadding.X+ImGui.GetStyle().ItemSpacing.X<=right)
                        ImGui.SameLine();
            }
            first=false;
            ImGui.BeginDisabled(disabled);
            bool pressed=NavTab(name,active&&!arcade || name=="Games"&&arcade,unit) || arcadeRoute==name&&!disabled;
            if(pressed){arcade=name=="Games";arcadeLoaded=false;arcadeRoute=null;}
            ImGui.EndDisabled();
            return pressed;
        }
        void Play(bool local)
        {
            boardMode=pokerMode=bowlingMode=dartsMode=false; CancelDartGesture();
            appearanceMode=collections=showTournaments=false;
            if(!onlineMode&&matchMode==local&&!computerMode) return;
            CancelComputerTurn(); computerMode=false;
            if(onlineMode) { onlineMode=false; showConnect=false; lobbyOpened=false; online.Dispose(); pendingSeatCheck=null; }
            matchMode=local; localStarted=false; localRack=0; localFeed.Clear(); match.Rack(); ResetAim();
        }
        if(Tab("Games",arcade,lockedMode||LobbyBusy)){CancelDartGesture();showTournaments=false;}
        if(Tab("Practice",main&&!onlineMode&&(!matchMode||computerMode),lockedMode&&matchMode)) Play(false);
        if(Tab("Local Match",main&&!onlineMode&&matchMode&&!computerMode,lockedMode&&(!matchMode||computerMode))) Play(true);
        if(Tab("Public Lobby",main&&onlineMode&&showConnect,lockedMode))
        {
            boardMode=pokerMode=bowlingMode=dartsMode=false; CancelDartGesture();
            appearanceMode=collections=showTournaments=false;
            if(!onlineMode) { CancelComputerTurn(); computerMode=false; ResetAim(); onlineMode=true; mirror.Rack(); shownSeq=-1; }
            showConnect=true;
        }
        if(onlineMode&&!string.IsNullOrEmpty(room)&&Tab("Match Table",main&&!showConnect))
        { boardMode=pokerMode=bowlingMode=dartsMode=false; CancelDartGesture(); appearanceMode=collections=showTournaments=false; showConnect=false; }
        if(Tab("Tournaments",showTournaments&&!appearanceMode)) { appearanceMode=collections=false; if(!showTournaments) OpenTournamentWindow(); }
        if(Tab("Darts",dartsMode&&!appearanceMode&&!collections&&!showTournaments))
        {
            appearanceMode=collections=showTournaments=false;
            if(!dartsMode) { CancelComputerTurn(); CancelDartGesture(); }
            dartsMode=true; boardMode=pokerMode=bowlingMode=false;
        }
        if(Tab("Bowling",bowlingMode&&!appearanceMode))
        { appearanceMode=collections=showTournaments=dartsMode=pokerMode=boardMode=false; bowlingMode=true; CancelComputerTurn(); CancelDartGesture(); }
        if(Tab("Poker",pokerMode&&!appearanceMode))
        { appearanceMode=collections=showTournaments=dartsMode=bowlingMode=boardMode=false; pokerMode=true; CancelComputerTurn(); CancelDartGesture(); }
        if(Tab("Card Games",boardMode&&BoardGame.IsCardGame(selectedBoardGame)&&!appearanceMode,lockedMode))
        {if(!BoardGame.IsCardGame(selectedBoardGame))ChooseBoardGame(BoardGameKind.Blackjack);appearanceMode=collections=showTournaments=dartsMode=bowlingMode=pokerMode=false;boardMode=true;CancelComputerTurn();CancelDartGesture();}
        if(Tab("Board Games",boardMode&&!BoardGame.IsCardGame(selectedBoardGame)&&!appearanceMode,lockedMode))
        {if(BoardGame.IsCardGame(selectedBoardGame))ChooseBoardGame(BoardGameKind.FiveDice);appearanceMode=collections=showTournaments=dartsMode=bowlingMode=pokerMode=false;boardMode=true;CancelComputerTurn();CancelDartGesture();}
        if(Tab("Appearances",appearanceMode))OpenAppearances();
    }
}
