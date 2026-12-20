using System.Numerics;
using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private sealed class BoardTurnReminder
    {
        private (string Game,int Seat,long Revision,CaseStage? Stage)? last;
        private long idleSince;
        private bool dismissed;

        public bool IsDue(string game,BoardGameView? state,int seat,long now)
        {
            int actor=state?.Quips?.Actor??state?.Mystery?.Actor??state?.Guild?.Actor??state?.Turn??-1;
            bool submitting=state?.Quips is {Phase:QuipPhase.Submit} q&&seat>=0&&seat<q.Submitted.Length&&seat!=q.Judge&&!q.Submitted[seat];
            if(state is null||state.Finished||seat<0||(!submitting&&seat!=actor)||seat>=state.SeatCount||state.Conceded[seat])
            {
                last=null;
                return false;
            }
            var current=(game,seat,state.Quips is {} quips?quips.Round*10L+(int)quips.Phase:state.ActionRevision,state.Mystery?.Stage);
            if(last!=current)
            {
                last=current;
                idleSince=now;
                dismissed=false;
            }
            return !dismissed&&now-idleSince>=60_000;
        }

        public void Dismiss()=>dismissed=true;
    }

    private readonly BoardTurnReminder localBoardReminder=new(),onlineBoardReminder=new();

    private void DrawBoardTurnReminders(long now)
    {
        var local=localBoard?.View(-1);
        int localSeat=localBoardBots?0:local?.Quips?.Actor??local?.Mystery?.Actor??local?.Guild?.Actor??local?.Turn??-1;
        var remote=online.Connected&&frame is { Session.WaitingForPlayers:false } current?current.Board:null;
        bool localDue=localBoardReminder.IsDue($"local:{boardLocalSequence}",local,localSeat,now);
        bool onlineDue=onlineBoardReminder.IsDue(remote is null?room:$"{room}:{frame?.Session?.Rack??0}",remote,online.Seat,now);
        if(onlineDue)DrawBoardTurnReminder(onlineBoardReminder,remote!.Kind,"Online",0);
        if(localDue)DrawBoardTurnReminder(localBoardReminder,local!.Kind,"Local",onlineDue?1:0);
    }

    private void DrawBoardTurnReminder(BoardTurnReminder reminder,BoardGameKind kind,string session,int index)
    {
        string game=new MatchOptions(BoardGame:kind).GameLabel;
        float unit=ImGui.GetFontSize()/16;
        var viewport=ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.WorkPos+new Vector2(viewport.WorkSize.X-18*unit,(42+85*index)*unit),
            ImGuiCond.Always,new Vector2(1,0));
        ImGui.PushStyleColor(ImGuiCol.WindowBg,0xff30261a);
        ImGui.PushStyleColor(ImGuiCol.Border,CircuitCyan);
        if(ImGui.Begin($"##Poolshark-board-reminder-{session}",ImGuiWindowFlags.NoDecoration|
            ImGuiWindowFlags.AlwaysAutoResize|ImGuiWindowFlags.NoSavedSettings|
            ImGuiWindowFlags.NoFocusOnAppearing|ImGuiWindowFlags.NoNavFocus))
        {
            if(CyanButton($"Your turn in {game}\nClick to dismiss"))reminder.Dismiss();
        }
        ImGui.End();
        ImGui.PopStyleColor(2);
    }
}
