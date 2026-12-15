using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private bool boardMode;
    private BoardGameKind selectedBoardGame;
    private int boardSeats=2, boardHeld, selectedLetter=-1, exchangeMask;
    private bool boardLocalRevealed, boardExchange;
    private string blankLetter="A", boardError="";
    private string boardDraftKey="";
    private int boardLocalSequence;
    private string boardRoomTitle="Board game night";
    private BoardGame? localBoard;
    private bool localBoardBots;
    private ComputerSkill boardBotSkill=ComputerSkill.Intermediate;
    private Task<BoardMove>? boardBotTask;
    private long boardBotDue;
    private int pendingWild=-1;
    private bool lastCardCall;
    private readonly List<LetterPlacement> placedLetters=[];

    private void ResetBoardDraft()
    {
        boardHeld=0;selectedLetter=-1;exchangeMask=0;boardExchange=false;placedLetters.Clear();boardError="";pendingWild=-1;lastCardCall=false;
    }

    private void DrawBoardGames(float unit,TableFrame? live=null)
    {
        DisplayHeading("BOARD GAMES  /  AFTER HOURS");
        if(live is null)
        {
            if(NavTab("Five Dice",selectedBoardGame==BoardGameKind.FiveDice,unit))
                ChooseBoardGame(BoardGameKind.FiveDice);
            ImGui.SameLine();
            if(NavTab("Crossword Tiles",selectedBoardGame==BoardGameKind.CrosswordTiles,unit))
                ChooseBoardGame(BoardGameKind.CrosswordTiles);
            ImGui.SameLine();
            if(NavTab("Color Match",selectedBoardGame==BoardGameKind.ColorMatch,unit))
                ChooseBoardGame(BoardGameKind.ColorMatch);
            ImGui.SameLine();
            if(NavTab("Midnight Case",selectedBoardGame==BoardGameKind.Mystery,unit))
                ChooseBoardGame(BoardGameKind.Mystery);
            if(localBoard is null){DrawBoardDirectory(unit);return;}
            if(ImGui.SmallButton("Back to game selection")){localBoard=null;boardBotTask=null;ResetBoardDraft();return;}
            if(localBoardBots)TickLocalBoardBot();
        }
        var state=live?.Board??localBoard!.View(-1);
        int actor=state.Mystery?.Actor??state.Turn;
        int viewer=live is null?(localBoardBots?0:actor):online.Seat;
        if(live is null&&state.Kind!=BoardGameKind.FiveDice&&!state.Finished&&(localBoardBots||boardLocalRevealed))
            state=localBoard!.View(viewer);
        string gameKey=live is null?$"local:{boardLocalSequence}":room;
        string key=$"{gameKey}:{state.Kind}:{viewer}:{state.Turn}";
        if(state.Kind==BoardGameKind.CrosswordTiles)key+=$":{state.Grid}:{state.Rack}";
        if(state.ColorMatch is {Hand: { } hand})key+=":"+string.Join(",",hand.Select(c=>c.Id));
        if(boardDraftKey!=key){boardDraftKey=key;ResetBoardDraft();}
        if(state.Rolls==0)boardHeld=0;
        string Player(int seat)=>live is null?(localBoardBots?(seat==0?"You":$"CPU {seat}"):$"Player {seat+1}"):SeatName(live,seat,true);
        string heading=state.Kind switch {BoardGameKind.FiveDice=>"FIVE DICE",BoardGameKind.CrosswordTiles=>"CROSSWORD TILES",BoardGameKind.Mystery=>"MIDNIGHT CASE",_=>"COLOR MATCH"};
        AccentText(heading);
        bool waiting=live?.Session?.WaitingForPlayers==true;
        bool canAct=!state.Finished&&!waiting&&viewer==actor&&(live is null||online.Connected);
        if(state.Finished)
            ImGui.TextWrapped(state.Winners.Length==0?"Game over":
                $"{(state.Winners.Length==1?"Winner":"Tie")} · {string.Join(" / ",state.Winners.Select(Player))}");
        else ImGui.TextWrapped(waiting?"Waiting for all active players to connect":$"{Player(actor)} to play");
        ImGui.TextWrapped(string.Join("  |  ",Enumerable.Range(0,state.SeatCount)
            .Select(i=>$"{Player(i)} · {(state.ColorMatch is { } colors?$"{colors.HandCounts[i]} cards":state.Mystery is { } mystery?(mystery.Eliminated[i]?"Evidence only":"Investigating"):state.Totals[i].ToString())}{(state.Conceded[i]?" · Conceded":"")}")));
        if(state.Message.Length>0)ImGui.TextWrapped(state.Message);
        if(boardError.Length>0)ImGui.TextWrapped(boardError);
        void Act(BoardMove move)
        {
            if(live is not null)
            {
                if(!online.Send(new("board-act",live.Seq,Board:move)))boardError="Could not send the action.";
                return;
            }
            if(!localBoard!.Apply(viewer,move,out string error)){boardError=error;return;}
            var after=localBoard.View(-1);
            if((after.Mystery?.Actor??after.Turn)!=viewer||after.Finished)boardLocalRevealed=false;
        }
        if(live is not null)
        {
            if(!online.Connected&&seats.Find(url,room) is { } saved&&ImGui.SmallButton("Reconnect to seat"))
                ConnectSeat(saved,true);
            if(viewer<0)DrawWatcherActions();
            if(online.Rejected>0&&online.ConnectionStatus!="Spectating"&&!online.ConnectionStatus.StartsWith("Connected as",StringComparison.Ordinal))
                ImGui.TextWrapped(online.ConnectionStatus);
        }
        if(!state.Finished&&viewer>=0&&!state.Conceded[viewer]&&(live is null?(!localBoardBots||state.Turn==viewer):online.Connected))
        {
            if(ImGui.SmallButton("Concede game"))ImGui.OpenPopup("Concede board game?");
            if(ImGui.BeginPopup("Concede board game?"))
            {
                ImGui.TextUnformatted("Give up your place in this game?");
                if(ImGui.Button("Concede")){Act(new("concede"));ImGui.CloseCurrentPopup();}
                ImGui.SameLine();
                if(ImGui.Button("Keep playing"))ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }
        }
        if(state.Kind==BoardGameKind.FiveDice)DrawFiveDice(state,viewer,canAct,unit,Act);
        else
        {
            if(live is null&&!localBoardBots&&!state.Finished&&!boardLocalRevealed)
            {
                if(ImGui.Button($"Reveal {Player(viewer)}'s private view"))boardLocalRevealed=true;
                canAct=false;
            }
            if(state.Kind==BoardGameKind.CrosswordTiles)DrawCrosswordTiles(state,canAct,unit,Act);
            else if(state.Kind==BoardGameKind.ColorMatch)DrawColorMatch(state,canAct,unit,Act);
            else DrawMystery(state,viewer,canAct,unit,Player,Act);
        }
    }

    private void ChooseBoardGame(BoardGameKind kind)
    {
        if(kind==selectedBoardGame)return;
        selectedBoardGame=kind;localBoard=null;boardBotTask=null;boardSeats=Math.Clamp(boardSeats,kind==BoardGameKind.Mystery?3:2,kind==BoardGameKind.CrosswordTiles?4:6);ResetBoardDraft();
    }

    private void DrawBoardDirectory(float unit)
    {
        ImGui.SetNextItemWidth(120*unit);
        ImGui.SliderInt("Room seats",ref boardSeats,selectedBoardGame==BoardGameKind.Mystery?3:2,selectedBoardGame==BoardGameKind.CrosswordTiles?4:6);
        if(ImGui.Button(selectedBoardGame==BoardGameKind.FiveDice?"Solo practice":"Local pass-and-play"))
        {
            localBoard=new(selectedBoardGame,selectedBoardGame==BoardGameKind.FiveDice?1:boardSeats);
            localBoardBots=false;boardLocalRevealed=false;boardLocalSequence++;ResetBoardDraft();return;
        }
        ImGui.SetNextItemWidth(145*unit);
        if(ImGui.BeginCombo("CPU difficulty",boardBotSkill.ToString()))
        {
            foreach(var skill in Enum.GetValues<ComputerSkill>())
                if(ImGui.Selectable(skill.ToString(),skill==boardBotSkill))boardBotSkill=skill;
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if(ImGui.Button("Play against computer"))
        {
            localBoard=new(selectedBoardGame,boardSeats);localBoardBots=true;
            boardBotTask=null;boardBotDue=0;boardLocalSequence++;ResetBoardDraft();return;
        }
        ImGui.Separator();
        AccentText("PUBLIC BOARD GAME ROOMS");
        if(!lobbyOpened){lobbyOpened=true;if(string.IsNullOrWhiteSpace(guestName))guestName=characterLabel();RefreshLobby();}
        ImGui.SetNextItemWidth(220*unit);
        ImGui.InputText("Display name##board",ref guestName,96);
        ImGui.SetNextItemWidth(220*unit);
        ImGui.InputText("Room name##board",ref boardRoomTitle,80);
        ImGui.BeginDisabled(LobbyBusy||string.IsNullOrWhiteSpace(guestName)||string.IsNullOrWhiteSpace(boardRoomTitle));
        if(CyanButton("Create public room"))
        {
            onlineMode=true;showConnect=false;pendingUrl=LobbyUrl;lobbyStatus="Creating room…";
            joining=lobby.Enter(pendingUrl,null,new(guestName.Trim(),boardRoomTitle.Trim(),
                Options:new(BoardGame:selectedBoardGame,BoardSeats:boardSeats),Cue:settings.Cue));
        }
        ImGui.EndDisabled();
        ImGui.SameLine();
        if(ImGui.SmallButton("Refresh rooms"))RefreshLobby();
        if(lobbyStatus.Length>0)ImGui.TextWrapped(lobbyStatus);
        if(ImGui.BeginChild("##board-room-list",new(0,0),true))
        {
            foreach(var entry in listings.Where(x=>x.Options.BoardGame==selectedBoardGame))
            {
                ImGui.PushID(entry.Code);
                ImGui.TextWrapped($"{entry.Title} · {entry.Seats}/{entry.Options.SeatsRequired} seated · {entry.Viewers} watching");
                ImGui.BeginDisabled(LobbyBusy||string.IsNullOrWhiteSpace(guestName));
                if(seats.Find(LobbyUrl,entry.Code) is { } saved)
                {
                    if(ImGui.SmallButton("Reconnect")){onlineMode=true;ConnectSeat(saved,true);}
                    ImGui.SameLine();
                }
                else if(entry.Seats<entry.Options.SeatsRequired)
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

    private void DrawFiveDice(BoardGameView state,int viewer,bool canAct,float unit,Action<BoardMove> act)
    {
        var dice=state.Dice!;
        for(int i=0;i<5;i++)
        {
            if(i>0)ImGui.SameLine();
            bool held=(boardHeld&(1<<i))!=0;
            var start=ImGui.GetCursorScreenPos();
            float size=42*unit;
            ImGui.BeginDisabled(!canAct||state.Rolls==0||state.Rolls>=3);
            if(ImGui.InvisibleButton($"##die-{i}",new(size)))boardHeld^=1<<i;
            ImGui.EndDisabled();
            var dl=ImGui.GetWindowDrawList();
            dl.AddRectFilled(start,start+new Vector2(size),held?0xff9feaf2:0xffebdfcd,7*unit);
            if(dice[i]>0)
            {
                void Pip(float x,float y)=>dl.AddCircleFilled(start+new Vector2(x,y)*size,3*unit,0xff2e2018);
                if(dice[i]%2==1)Pip(.5f,.5f);
                if(dice[i]>=2){Pip(.28f,.28f);Pip(.72f,.72f);}
                if(dice[i]>=4){Pip(.28f,.72f);Pip(.72f,.28f);}
                if(dice[i]==6){Pip(.28f,.5f);Pip(.72f,.5f);}
            }
        }
        ImGui.SameLine();
        ImGui.BeginDisabled(!canAct||state.Rolls>=3);
        if(ImGui.Button(state.Rolls==0?"Roll dice":$"Roll again ({3-state.Rolls} left)"))act(new("roll",boardHeld));
        ImGui.EndDisabled();
        ImGui.TextDisabled("Click dice to hold them. Choose an unused score row to end your turn.");
        if(ImGui.BeginChild("##dice-scorecard",new(0,0),true))
        {
            if(ImGui.BeginTable("##dice-scores",state.SeatCount+1,ImGuiTableFlags.Borders|ImGuiTableFlags.RowBg))
            {
                ImGui.TableSetupColumn("Category");
                for(int i=0;i<state.SeatCount;i++)ImGui.TableSetupColumn($"Seat {i+1}");
                ImGui.TableHeadersRow();
                for(int row=0;row<BoardGame.DiceCategories.Count;row++)
                {
                    ImGui.TableNextRow();ImGui.TableNextColumn();ImGui.TextUnformatted(BoardGame.DiceCategories[row]);
                    for(int i=0;i<state.SeatCount;i++)
                    {
                        ImGui.TableNextColumn();
                        int? score=state.Cards![i][row];
                        if(i==viewer&&canAct&&state.Rolls>0&&!score.HasValue)
                        {
                            if(ImGui.SmallButton($"{BoardGame.DiceScore(dice,row)}##dice-score-{row}"))act(new("score",row));
                        }
                        else ImGui.TextUnformatted(score?.ToString()??"—");
                    }
                }
                ImGui.EndTable();
            }
        }
        ImGui.EndChild();
    }

    private void DrawCrosswordTiles(BoardGameView state,bool canAct,float unit,Action<BoardMove> act)
    {
        bool hasRack=state.Rack is {Length:>0};
        ImGui.TextDisabled($"{state.Bag} tiles in bag · 2L/3L letter bonus · 2W/3W word bonus");
        ImGui.BeginDisabled(!canAct||!hasRack);
        for(int i=0;i<(state.Rack?.Length??0);i++)
        {
            if(i>0)ImGui.SameLine();
            char letter=state.Rack![i];
            bool used=placedLetters.Any(t=>t.RackIndex==i);
            bool selected=boardExchange?(exchangeMask&(1<<i))!=0:selectedLetter==i;
            ImGui.BeginDisabled(used);
            if(selected)ImGui.PushStyleColor(ImGuiCol.Button,0xff735930);
            if(ImGui.Button($"{letter} {BoardGame.LetterValue(letter)}##rack-{i}",new(39*unit,0)))
            {
                if(boardExchange)exchangeMask^=1<<i;
                else selectedLetter=i;
            }
            if(selected)ImGui.PopStyleColor();
            ImGui.EndDisabled();
        }
        if(selectedLetter>=0&&state.Rack?[selectedLetter]=='?')
        {
            ImGui.SetNextItemWidth(72*unit);ImGui.InputText("Blank letter",ref blankLetter,4);
        }
        if(ImGui.Button(boardExchange?"Place tiles":"Exchange mode"))
        {boardExchange=!boardExchange;exchangeMask=0;selectedLetter=-1;placedLetters.Clear();}
        ImGui.SameLine();
        if(boardExchange)
        {
            if(ImGui.Button("Exchange selected"))act(new("exchange",exchangeMask));
        }
        else
        {
            if(ImGui.Button("Play word"))act(new("place",Tiles:[..placedLetters]));
            ImGui.SameLine();
            if(ImGui.Button("Clear tiles"))ResetBoardDraft();
        }
        ImGui.SameLine();
        if(ImGui.Button("Pass"))act(new("pass"));
        ImGui.EndDisabled();
        float gap=2*unit;
        float maxSide=Math.Min(ImGui.GetContentRegionAvail().Y,ImGui.GetContentRegionAvail().X);
        float tile=Math.Clamp((maxSide-gap*12)/13,18*unit,35*unit);
        if(ImGui.BeginChild("##crossword-grid",new(0,0),true))
        {
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing,new Vector2(gap));
            for(int cell=0;cell<state.Grid!.Length;cell++)
            {
                if(cell%BoardGame.GridSize!=0)ImGui.SameLine();
                var draft=placedLetters.FirstOrDefault(t=>t.Cell==cell);
                char letter=draft is null?state.Grid[cell]:state.Rack![draft.RackIndex]=='?'?draft.Letter:state.Rack[draft.RackIndex];
                var bonus=BoardGame.Bonus(cell);
                string label=letter!='.'?letter.ToString():bonus.Word>1?$"{bonus.Word}W":bonus.Letter>1?$"{bonus.Letter}L":"";
                var fill=letter!='.'?(draft is not null?0xff39766e:0xff655541):bonus.Word>1?0xff53406b:bonus.Letter>1?0xff654b31:0xff323d30;
                ImGui.PushStyleColor(ImGuiCol.Button,fill);
                if(ImGui.Button($"{label}##cell-{cell}",new(tile))&&canAct&&!boardExchange)
                {
                    if(draft is not null)placedLetters.Remove(draft);
                    else if(letter=='.'&&selectedLetter>=0&&!placedLetters.Any(t=>t.RackIndex==selectedLetter))
                    {
                        char blank=blankLetter.Length==1?char.ToUpperInvariant(blankLetter[0]):' ';
                        if(state.Rack![selectedLetter]!='?'||blank is >= 'A' and <= 'Z')
                        {placedLetters.Add(new(cell,selectedLetter,blank));selectedLetter=-1;}
                    }
                }
                ImGui.PopStyleColor();
            }
            ImGui.PopStyleVar();
        }
        ImGui.EndChild();
    }
}



