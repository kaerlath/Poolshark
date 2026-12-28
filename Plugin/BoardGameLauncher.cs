using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private sealed record BoardLauncherGame(BoardGameKind Kind,string Title,string Cover,string Description,
        string Players,string[] Rules);

    private static readonly BoardLauncherGame[] BoardTitles=
    [
        new(BoardGameKind.FiveDice,"Five Dice","five-dice.png",
            "Build scoring combinations with five dice. Decide what to keep now and which categories to save for later.",
            "Solo practice · 2–6 players",
            ["Roll up to three times per turn.","Hold the dice you want to keep between rolls.",
             "Score one unused category. Highest total wins."]),
        new(BoardGameKind.CrosswordTiles,"Crossword Tiles","crossword-tiles.png",
            "Turn your letter rack into connected words on a 13 × 13 board. Bonus squares reward careful placement.",
            "2–4 players · English word list",
            ["Select a rack tile and place it on the board.","Build a valid word and use letter or word bonuses.",
             "Exchange tiles when the bag allows it, or pass."]),
        new(BoardGameKind.ColorMatch,BoardGame.GemsTitle,"color-match.png",
            "Empty your hand by matching the active color or rank. Action cards can change the direction and force extra draws.",
            "2–6 players · Private hands",
            ["Match the color or rank on the discard pile.","Draw a card or use an action card when allowed.",
             "Call last card before going down to one. First out wins."]),
        new(BoardGameKind.Mystery,BoardGame.MysteryTitle,"final-final-fantasy.png",
            "Travel between nine destinations, question suspects, and use your private evidence to solve the case.",
            "3–6 players · Deduction and private evidence",
            ["Roll the die to travel. Enter a destination to make an inquiry.",
             "Track which suspects, weapons, and locations you can rule out.",
             "Make a final accusation when you think you know all three."]),
        new(BoardGameKind.Guild,BoardGame.GuildTitle,"guild-and-gild.png",
            "Build a fortune across two rings of a fantasy market city.", "2–8 players · Property trading",
            ["Roll and choose a route at a passage.","Buy deeds, bid at auction, and trade with other players.",
             "Upgrade districts, take contracts, and watch for the Fae Ring."]),
        new(BoardGameKind.Skyline,BoardGame.SkylineTitle,"skyline-express.png","Connect Eorzea and the Far East with fleets of airships. Compete for airways and complete voyage contracts.","2–5 players · Strategy and private contracts",["Draw matching fleet cards or deploy airships.","Connect ports through your own airways.","Score routes and fulfilled contracts when the last flights begin."]),
        new(BoardGameKind.BrightTrial,BoardGame.BrightTrialTitle,"the-bright-trial.png","Collect six seals by answering trivia, then navigate to the Grand Trial at the heart of the board.","2–6 players · Trivia and movement",["Roll a die and choose a reachable space.","Answer within 20 seconds to earn the category seal.","Enter the center with all six seals and answer the final question."])
        ,new(BoardGameKind.Airship,BoardGame.AirshipTitle,"airship-command.png","Deploy a crystal-powered fleet and fire at hidden vessels in enemy airspace.","2 players · Hidden fleets",["Arrange and rotate five ships on your private chart.","Take turns firing at untested sectors.","Sink the rival fleet to win."])
        ,new(BoardGameKind.Crowns,BoardGame.CrownsTitle,"crowns-of-eorzea.png","Command the Gold Legion or Obsidian Host in classic chess.","2 players · Chess",["Select a figurine and legal destination.","Use castling, en passant, and promotion where legal.","Checkmate the opponent's king."])
        ,new(BoardGameKind.CrystalKings,BoardGame.CrystalKingsTitle,"crystal-kings.png","Crown crystal warriors in American checkers.","2 players · Checkers",["Move diagonally and take all compulsory jumps.","Continue jumping with the same crystal until the sequence ends.","Crown a crystal on the far rank; eliminate or block your opponent."])
        ,new(BoardGameKind.AetherFour,BoardGame.AetherFourTitle,"aether-four.png","Drop glowing crystals into an enchanted frame.","2 players · Four in a row",["Choose a column and drop a crystal.","Connect four horizontally, vertically or diagonally.","A full board without a line is a draw."])
        ,new(BoardGameKind.Phantom,BoardGame.PhantomTitle,"phantom-of-uldah.png","Investigators hunt a hidden fugitive across an original city map.","3–6 players · Hidden movement",["Spend transport tickets to move through the city.","The Phantom reveals their location at intervals.","Investigators capture the Phantom, or the Phantom escapes."])
        ,new(BoardGameKind.Wyrms,BoardGame.WyrmsTitle,"wyrms-and-waygates.png","Race adventurers through an enchanted landscape, with surprising Adventure cards.","2–6 players · Dice race",["Choose a fantasy figurine and roll the die.","Waygates carry you forward; wyrms send you backward.","Roll 3 or 6 to resolve an Adventure card. Reach space 100 exactly."])
        ,new(BoardGameKind.Dominion,BoardGame.DominionTitle,"crystal-dominion.png","Claim the crystal citadel through strategic movement and walls. Enclose more territory than your opponents.","2–4 players · Strategic territory control",["Place your pieces, then move a piece zero, one or two orthogonal steps.","Build one wall beside its final position. Three- and four-player games allow one wall break per player.","Claim regions containing only your pieces. Highest territory score wins; largest region breaks ties."])
        ,new(BoardGameKind.Quips,BoardGame.QuipsTitle,"cards-against-eorzea.png","Hilarious prompts, ridiculous answers, and a rotating judge. Mix fantasy and community decks for an unforgettable party night.","3–10 players · Private hands and anonymous answers",["Everyone except the judge submits answers to fill the prompt.","The judge awards a point to their favorite anonymous answer.","Reveal the authors, rotate the judge, and race to the target score."])
    ];

    private Dalamud.Interface.Textures.TextureWraps.IDalamudTextureWrap? GetBoardCover(BoardLauncherGame game)
        => game.Cover.Length==0?null:textures.GetFromFile(Path.Combine(assetDirectory,"BoardCovers",game.Cover)).GetWrapOrDefault();

    private void DrawBoardGameTabs(float unit)
    {
        float right=ImGui.GetCursorScreenPos().X+ImGui.GetContentRegionAvail().X;
        using var face=fonts.Display?.Push();
        for(int i=0;i<BoardLauncherGames.Length;i++)
        {
            var game=BoardLauncherGames[i];
            if(localBoard is not null)
            {
                if(i>0&&ImGui.GetItemRectMax().X+ImGui.CalcTextSize(game.Title).X+22*unit<=right)ImGui.SameLine();
                if(NavTab(game.Title,game.Kind==selectedBoardGame,unit))ChooseBoardGame(game.Kind);
                continue;
            }

            const float thumbnail=33;
            float height=43*unit;
            float width=ImGui.CalcTextSize(game.Title).X+(thumbnail+24)*unit;
            if(i>0&&ImGui.GetItemRectMax().X+width+ImGui.GetStyle().ItemSpacing.X<=right)ImGui.SameLine();
            bool selected=game.Kind==selectedBoardGame;
            ImGui.PushStyleColor(ImGuiCol.Button,selected?0xff504322:0xff34291d);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered,0xff655033);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive,0xff745840);
            if(ImGui.Button($"##board-launcher-{game.Kind}",new(width,height)))ChooseBoardGame(game.Kind);
            ImGui.PopStyleColor(3);
            var p=ImGui.GetItemRectMin();
            var draw=ImGui.GetWindowDrawList();
            var origin=p+new Vector2(5*unit);
            if(GetBoardCover(game) is { } cover)
                draw.AddImage(cover.Handle,origin,origin+new Vector2(thumbnail*unit));
            else if(BoardGame.TrickGame(game.Kind))
                PokerSuit(draw,game.Kind==BoardGameKind.Euchre?0:game.Kind==BoardGameKind.Hearts?2:3,origin+new Vector2(thumbnail*unit/2),thumbnail*unit*.40f,game.Kind==BoardGameKind.Hearts?0xff8275ff:0xffffde91);
            float textWidth=ImGui.CalcTextSize(game.Title).X;
            PokerLabel(draw,game.Title,p+new Vector2((thumbnail+12)*unit+textWidth/2,height/2),
                ImGui.GetFontSize(),selected?CircuitCyan:0xffebdfd4);
            if(selected)draw.AddRect(p,p+new Vector2(width,height),CircuitCyan,4*unit);
            if(ImGui.IsItemHovered())ImGui.SetTooltip(game.Title);
        }
    }

    private void DrawBoardDirectory(float unit)
    {
        var game=BoardLauncherGames.First(entry=>entry.Kind==selectedBoardGame);
        if(!lobbyOpened)
        {
            lobbyOpened=true;
            if(string.IsNullOrWhiteSpace(guestName))guestName=characterLabel();
            RefreshLobby();
        }
        if(ImGui.BeginChild("##board-launcher-content",Vector2.Zero,false))
        {
            float width=ImGui.GetContentRegionAvail().X;
            bool wide=width>=850*unit;
            bool split=width>=530*unit;
            if(split)
            {
                if(ImGui.BeginTable("##board-launcher",wide?3:2,ImGuiTableFlags.SizingStretchProp|ImGuiTableFlags.BordersInnerV))
                {
                    ImGui.TableSetupColumn("Cover",ImGuiTableColumnFlags.WidthStretch,1.13f);
                    ImGui.TableSetupColumn("Quick rules",ImGuiTableColumnFlags.WidthStretch,.85f);
                    if(wide)ImGui.TableSetupColumn("Start playing",ImGuiTableColumnFlags.WidthStretch,.79f);
                    ImGui.TableNextColumn();DrawBoardCover(game,unit);
                    ImGui.TableNextColumn();ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg,0xff312418);DrawBoardOverview(game);
                    if(wide){ImGui.TableNextColumn();ImGui.TableSetBgColor(ImGuiTableBgTarget.CellBg,0xff312418);DrawBoardSetup();}
                    ImGui.EndTable();
                }
                if(!wide)DrawBoardSetup();
            }
            else
            {
                DrawBoardCover(game,unit);
                DrawBoardOverview(game);
                DrawBoardSetup();
            }
            if(localBoard is null)DrawBoardPublicRooms(unit);
        }
        ImGui.EndChild();
    }

    private void DrawBoardCover(BoardLauncherGame game,float unit)
    {
        float size=Math.Min(ImGui.GetContentRegionAvail().X,500*unit);

        if(GetBoardCover(game) is { } cover)
        {
            ImGui.Image(cover.Handle,new Vector2(size));
            return;
        }

        if(BoardGame.IsCardGame(game.Kind)){
            var pos=ImGui.GetCursorScreenPos();
            NeonImage(3,pos,new(size,size*.5f));ImGui.Dummy(new(size,size*.5f));
            CardStrip(game.Kind switch{BoardGameKind.Euchre=>[48,9,51,50,49],BoardGameKind.Spades=>[49,50,51],BoardGameKind.Hearts=>[36,37,38],BoardGameKind.Blackjack=>[12,24],BoardGameKind.GoFish=>[10,23,36,49],_=>[11,25]},unit);
            return;
        }
        if(game.Kind==BoardGameKind.Quips){DrawQuipCover(size,unit);return;}
        DisplayHeading(game.Title);
        ImGui.TextDisabled("Loading cover…");
        ImGui.Dummy(new(0,Math.Min(size,160*unit)));
    }

    private void DrawBoardOverview(BoardLauncherGame game)
    {
        DisplayHeading(game.Title);
        ImGui.TextWrapped(game.Description);
        ImGui.Spacing();
        ImGui.TextWrapped(game.Players);
        ImGui.Spacing();
        AccentText("HOW TO PLAY");
        for(int i=0;i<game.Rules.Length;i++)ImGui.TextWrapped($"{i+1}. {game.Rules[i]}");
    }

    private void DrawBoardSetup()
    {
        DisplayHeading("Start playing");
        if(BoardGame.TrickGame(selectedBoardGame))TrickSetup();else {
        ImGui.TextUnformatted("Seats");
        ImGui.SetNextItemWidth(-1);
        ImGui.SliderInt("##board-seats",ref boardSeats,BoardGame.MinimumBoardSeats(selectedBoardGame),BoardGame.MaximumBoardSeats(selectedBoardGame));
        }
        if(selectedBoardGame==BoardGameKind.Guild)DrawGuildFormat();
        if(selectedBoardGame==BoardGameKind.Quips)DrawQuipSetup();
        ImGui.TextUnformatted("CPU difficulty");
        ImGui.SetNextItemWidth(-1);
        if(ImGui.BeginCombo("##board-cpu-skill",boardBotSkill.ToString()))
        {
            foreach(var skill in Enum.GetValues<ComputerSkill>())
                if(ImGui.Selectable(skill.ToString(),skill==boardBotSkill))boardBotSkill=skill;
            ImGui.EndCombo();
        }
        if(selectedBoardGame==BoardGameKind.Blackjack&&ImGui.Button("Solo against dealer")){StartBoardGame(true,1);return;}
        if(CyanButton("Play against computer")){StartBoardGame(true);return;}
        if(ImGui.Button(selectedBoardGame==BoardGameKind.FiveDice?"Solo practice":"Local pass-and-play"))
        {StartBoardGame(false);return;}

        ImGui.Spacing();
        AccentText("HOST A PUBLIC ROOM");
        if(!BoardGame.TrickGame(selectedBoardGame)){
        ImGui.TextUnformatted("Maximum players");
        ImGui.SetNextItemWidth(-1);
        ImGui.SliderInt("##board-capacity",ref boardCapacity,BoardGame.MinimumBoardSeats(selectedBoardGame),BoardGame.MaximumBoardSeats(selectedBoardGame));
        ImGui.TextWrapped("Start when enough players have joined.");}else ImGui.TextWrapped("All four seats must be filled.");
        ImGui.TextUnformatted("Display name");
        ImGui.SetNextItemWidth(-1);
        ImGui.InputText("##board-guest",ref guestName,96);
        ImGui.TextUnformatted("Room name");
        ImGui.SetNextItemWidth(-1);
        ImGui.InputText("##board-room",ref boardRoomTitle,80);
        ImGui.BeginDisabled(LobbyBusy||string.IsNullOrWhiteSpace(guestName)||string.IsNullOrWhiteSpace(boardRoomTitle));
        if(ImGui.Button("Create public room"))
        {
            onlineMode=true;showConnect=false;pendingUrl=LobbyUrl;lobbyStatus="Creating room…";
            joining=lobby.Enter(pendingUrl,null,new(guestName.Trim(),boardRoomTitle.Trim(),
                Options:new(BoardGame:selectedBoardGame,BoardSeats:boardCapacity,FlexibleBoardLobby:true,GuildRounds:guildRounds,QuipPacks:quipPacks,QuipTarget:quipGoal,QuipTimer:quipTimerSeconds,Rules:SelectedTrickRules),Cue:settings.Cue));
        }
        ImGui.EndDisabled();
    }

    private readonly BoardGame.TrialQuestionDeck localTrialDeck=new();

    private void StartBoardGame(bool bots,int? replaySeats=null)
    {
        int seats=replaySeats??(!bots&&selectedBoardGame==BoardGameKind.FiveDice?1:boardSeats);
        localBoard=new(selectedBoardGame,seats,guildRounds,quipPacks:quipPacks,quipTarget:quipGoal,quipTimer:quipTimerSeconds,trialDeck:localTrialDeck,rules:SelectedTrickRules);
        localBoardBots=bots;
        boardLocalRevealed=false;
        boardBotTask=null;
        boardBotDue=0;
        boardLocalSequence++;
        ResetBoardDraft();
    }

    private void DrawBoardPublicRooms(float unit)
    {
        ImGui.Spacing();
        ImGui.Separator();
        AccentText("PUBLIC ROOMS");
        ImGui.SameLine();
        if(ImGui.SmallButton("Refresh rooms"))RefreshLobby();
        if(lobbyStatus.Length>0)ImGui.TextWrapped(lobbyStatus);
        if(ImGui.BeginChild("##board-room-list",new(0,Math.Max(100*unit,ImGui.GetContentRegionAvail().Y)),true))
        {
            var rooms=listings.Where(entry=>entry.Options.BoardGame==selectedBoardGame).ToArray();
            if(rooms.Length==0&&!LobbyBusy)ImGui.TextDisabled("No public rooms for this game.");
            foreach(var entry in rooms)
            {
                ImGui.PushID(entry.Code);
                ImGui.TextWrapped($"{entry.Title} · {entry.Seats}/{entry.Options.SeatsRequired} seated · {entry.Viewers} watching{(entry.AcceptingPlayers==false?" · Watch only":"")}");
                ImGui.BeginDisabled(LobbyBusy||string.IsNullOrWhiteSpace(guestName));
                if(seats.Find(LobbyUrl,entry.Code) is { } saved)
                {
                    if(ImGui.SmallButton("Reconnect")){onlineMode=true;ConnectSeat(saved,true);}
                    ImGui.SameLine();
                }
                else if(entry.AcceptingPlayers!=false&&entry.Seats<entry.Options.SeatsRequired)
                {
                    if(ImGui.SmallButton("Join")){onlineMode=true;OpenPublicTable(entry);}
                    ImGui.SameLine();
                }
                if(ImGui.SmallButton("Watch")){onlineMode=true;OpenPublicTable(entry,true);}
                ImGui.EndDisabled();
                ImGui.Separator();ImGui.PopID();
            }
        }
        ImGui.EndChild();
    }

}






