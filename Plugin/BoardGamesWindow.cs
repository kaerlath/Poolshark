using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private bool boardMode;
    private BoardGameKind selectedBoardGame;
    private int boardSeats=2, boardCapacity=6, boardHeld, selectedLetter=-1, exchangeMask;
    private bool boardLocalRevealed, boardExchange;
    private string blankLetter="A", boardError="";
    private string boardDraftKey="";
    private int boardLocalSequence;
    private (string Game,long Revision) boardDiceRollKey;
    private long boardDiceRollUntil;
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
        DisplayHeading(BoardGame.IsCardGame(live?.Board?.Kind??selectedBoardGame)?"CARD GAMES  /  AFTER HOURS":"BOARD GAMES  /  AFTER HOURS");
        if(live is null)
        {
            DrawBoardGameTabs(unit);
            if(localBoard is null){DrawBoardDirectory(unit);return;}
            if(ImGui.SmallButton("Back to game selection")){localBoard=null;boardBotTask=null;ResetBoardDraft();return;}
            if(boardBotTask is null&&(localBoard!.TickQuipTimer()||localBoard.TickDominionTimer()||localBoard.TickTrialTimer())){boardBotDue=0;boardLocalRevealed=false;}
            if(localBoardBots)TickLocalBoardBot();
        }
        if(live?.Session?.BoardLobby is {Recruiting:true} recruitment){DrawBoardLobby(live,recruitment);return;}
        var state=live?.Board??localBoard!.View(-1);
        int actor=state.Quips?.Actor??state.Mystery?.Actor??state.Guild?.Actor??state.Turn;
        int viewer=live is null?(localBoardBots?0:actor):online.Seat;
        if(live is null&&state.Kind!=BoardGameKind.FiveDice&&!state.Finished&&(localBoardBots||boardLocalRevealed))
            state=localBoard!.View(viewer);
        string gameKey=live is null?$"local:{boardLocalSequence}":$"{room}:{live.Session?.Rack??0}";
        string key=$"{gameKey}:{state.Kind}:{viewer}:{state.Turn}";
        if(state.Kind==BoardGameKind.CrosswordTiles)key+=$":{state.Grid}:{state.Rack}";
        if(state.ColorMatch is {Hand: { } hand})key+=":"+string.Join(",",hand.Select(c=>c.Id));
        if(boardDraftKey!=key){boardDraftKey=key;ResetBoardDraft();}
        if(state.Rolls==0)boardHeld=0;
        int resultViewer=state.CompletedViewer??viewer;
        string Player(int seat)=>state.CompletedPlayers is { } names?names[seat]:live is null?(localBoardBots?(seat==0?"You":$"CPU {seat}"):$"Player {seat+1}"):SeatName(live,seat,true);
        string heading=state.CardTable==null?"CROSSWORD TILES":CardTitles.First(g=>g.Kind==state.Kind).Title;
        if(!BoardGame.IsNewClassic(state.Kind)&&state.Kind is not (BoardGameKind.FiveDice or BoardGameKind.ColorMatch or BoardGameKind.Mystery or BoardGameKind.Guild or BoardGameKind.Skyline or BoardGameKind.BrightTrial or BoardGameKind.Quips or BoardGameKind.Dominion))AccentText(heading);
        bool waiting=live?.Session?.WaitingForPlayers==true;
        long now=Environment.TickCount64;
        if(boardDiceRollKey.Game!=gameKey)
        {
            boardDiceRollKey=(gameKey,0);
            boardDiceRollUntil=0;
        }
        if(state.DiceRoll is { } roll&&boardDiceRollKey.Revision!=roll.Revision)
        {
            boardDiceRollKey=(gameKey,roll.Revision);
            // Keep the received roll visible through its own post-roll effect.
            if(state.ActionRevision==roll.Revision)
            {
                int toss=state.Kind switch
                {
                    BoardGameKind.FiveDice=>DiceRollDuration,
                    BoardGameKind.Guild=>950,
                    BoardGameKind.Mystery=>CaseRollDuration,
                    BoardGameKind.BrightTrial=>1150+(int)(roll.Seed%401),
                    BoardGameKind.Wyrms=>WyrmDiceDuration,
                    _=>0
                };
                boardDiceRollUntil=now+toss+RollEffectDuration(roll);
            }
        }
        bool canSubmit=live is not null&&state.Quips is {Phase:QuipPhase.Submit} quip&&viewer>=0&&viewer<state.SeatCount&&viewer!=quip.Judge&&!state.Conceded[viewer]&&!quip.Submitted[viewer];
        bool canAct=!state.Finished&&!waiting&&(viewer==actor||canSubmit)&&now>=boardDiceRollUntil&&(live is null||online.Connected);
        if(!BoardGame.IsNewClassic(state.Kind)&&state.Kind is not (BoardGameKind.FiveDice or BoardGameKind.ColorMatch or BoardGameKind.Mystery or BoardGameKind.Guild or BoardGameKind.Skyline or BoardGameKind.BrightTrial or BoardGameKind.Quips or BoardGameKind.Dominion))
        {
            if(state.Finished)
                ImGui.TextWrapped(BoardResultHeading(state,resultViewer,Player));
            else ImGui.TextWrapped(waiting?"Waiting for all active players to connect":$"{Player(actor)} to play");
            ImGui.TextWrapped(string.Join("  |  ",Enumerable.Range(0,state.SeatCount)
                .Select(i=>$"{Player(i)} · {(state.ColorMatch is { } colors?$"{colors.HandCounts[i]} cards":state.Mystery is { } mystery?(mystery.Eliminated[i]?"Evidence only":"Investigating"):state.Totals[i].ToString())}{(state.Conceded[i]?" · Conceded":"")}")));
            if(state.Message.Length>0)ImGui.TextWrapped(state.Message);
        }
        if(boardError.Length>0)ImGui.TextWrapped(boardError);
        void Act(BoardMove move)
        {
            move=WithDiceStyle(move);
            if(live is not null)
            {
                if(!online.Send(new("board-act",live.Seq,Board:move)))boardError="Could not send the action.";
                return;
            }
            if(!localBoard!.Apply(viewer,move,out string error)){boardError=error;return;}
            var after=localBoard.View(-1);
            if((after.Quips?.Actor??after.Mystery?.Actor??after.Guild?.Actor??after.Turn)!=viewer||after.Finished)boardLocalRevealed=false;
        }
        if(live is not null)
        {
            if(viewer<0)DrawWatcherActions();
            DrawBoardSeatRecovery(live,state);
            if(online.Rejected>0&&online.ConnectionStatus!="Spectating"&&!online.ConnectionStatus.StartsWith("Connected as",StringComparison.Ordinal))
                ImGui.TextWrapped(online.ConnectionStatus);
        }
        bool fixedConcedeLayout=state.Kind is BoardGameKind.Crowns or BoardGameKind.CrystalKings or BoardGameKind.AetherFour or BoardGameKind.Airship or BoardGameKind.Wyrms or BoardGameKind.Guild or BoardGameKind.Mystery or BoardGameKind.Dominion;
        bool canConcede=live is null?(!localBoardBots||state.Turn==viewer):online.Connected;
        if(!state.Finished&&viewer>=0&&!state.Conceded[viewer]&&(fixedConcedeLayout||canConcede))
        {
            ImGui.BeginDisabled(!canConcede);
            if(ImGui.SmallButton("Concede game"))ImGui.OpenPopup("Concede board game?");
            ImGui.EndDisabled();
            if(ImGui.BeginPopup("Concede board game?"))
            {
                ImGui.TextUnformatted("Give up your place in this game?");
                if(ImGui.Button("Concede")){Act(new("concede"));ImGui.CloseCurrentPopup();}
                ImGui.SameLine();
                if(ImGui.Button("Keep playing"))ImGui.CloseCurrentPopup();
                ImGui.EndPopup();
            }
        }
        DrawBoardWinnerBanner(state,gameKey,unit,Player);
        if(state.Finished)
        {
            if(live is null)
            {
                if(CyanButton("Play again")){StartBoardGame(localBoardBots,state.SeatCount);return;}
            }
            else if(live.Session is { } session&&!live.Tournament)
            {
                if(viewer>=0)
                {
                    bool ready=session.ReadySeats.Contains(viewer);
                    ImGui.BeginDisabled(!online.Connected);
                    if(CyanButton(ready?"Cancel ready":"Ready for rematch")&&
                       !online.Send(new(ready?"unready-rack":"ready-rack",session.Rack)))
                        boardError="Could not update rematch readiness.";
                    ImGui.EndDisabled();
                    ImGui.SameLine();
                    ImGui.BeginDisabled(!online.Connected);
                    if(ImGui.Button("Stand up")&&!online.Send(new("board-stand",session.Rack)))
                        boardError="Could not leave the seat.";
                    ImGui.EndDisabled();
                    ImGui.SameLine();
                }
                else if(live.Guests is { } guests)
                {
                    foreach(int seat in Enumerable.Range(0,state.SeatCount).Where(i=>!guests.Any(g=>g.Seat==i)))
                    {
                        ImGui.BeginDisabled(!online.Connected);
                        if(CyanButton($"Take seat {seat+1}")&&!online.Send(new("board-sit",session.Rack,TargetSeat:seat)))
                            boardError="Could not take the seat.";
                        ImGui.EndDisabled();
                    }
                }
                ImGui.TextUnformatted($"Ready {session.ReadySeats.Length}/{state.SeatCount}");
                if(session.BoardLobby is not null&&online.Owner){ImGui.BeginDisabled(!online.Connected);if(CyanButton("Open lobby again"))online.Send(new("board-reopen",session.Rack));ImGui.EndDisabled();}
            }
        }
        if(state.Kind==BoardGameKind.Dominion)DrawDominion(state,viewer,waiting,canAct,unit,gameKey,Player,Act,live is not null);
        else if(state.Kind==BoardGameKind.BrightTrial)DrawBrightTrial(state,viewer,canAct,waiting,live is not null,unit,gameKey,Player,Act);
        else if(state.Kind==BoardGameKind.Guild)DrawGuildGame(state,viewer,resultViewer,waiting,canAct,unit,gameKey,Player,Act);
        else if(state.Kind is BoardGameKind.Crowns or BoardGameKind.CrystalKings or BoardGameKind.AetherFour or BoardGameKind.Wyrms)DrawNewClassic(state,viewer,canAct,unit,gameKey,Player,Act);
        else if(state.Kind==BoardGameKind.FiveDice)DrawFiveDice(state,resultViewer,canAct,unit,gameKey,waiting,Player,Act);
        else
        {
            if(live is null&&!localBoardBots&&!state.Finished&&!boardLocalRevealed)
            {
                if(ImGui.Button($"Reveal {Player(viewer)}'s private view"))boardLocalRevealed=true;
                canAct=false;
            }
            if(state.CardTable!=null)DrawCards(state,viewer,canAct,unit,Player,Act);
            else if(state.Kind is BoardGameKind.Airship or BoardGameKind.Phantom)DrawNewClassic(state,viewer,canAct,unit,gameKey,Player,Act);
            else if(state.Kind==BoardGameKind.CrosswordTiles)DrawCrosswordTiles(state,canAct,unit,Act);
            else if(state.Kind==BoardGameKind.Skyline)DrawSkyline(state,viewer,canAct,unit,Player,Act);

            else if(state.Kind==BoardGameKind.Quips)DrawQuips(state,viewer,waiting,canAct,unit,gameKey,Player,Act,live is not null);
            else if(state.Kind==BoardGameKind.ColorMatch)DrawColorMatch(state,resultViewer,waiting,canAct,unit,gameKey,Player,Act);
            else DrawMystery(state,resultViewer,waiting,canAct,unit,gameKey,Player,Act);
        }
    }

    private void ChooseBoardGame(BoardGameKind kind)
    {
        if(kind==selectedBoardGame)return;
        selectedBoardGame=kind;boardCapacity=BoardGame.MaximumBoardSeats(kind);localBoard=null;boardBotTask=null;boardSeats=Math.Clamp(boardSeats,BoardGame.MinimumBoardSeats(kind),BoardGame.MaximumBoardSeats(kind));ResetBoardDraft();
    }

}




