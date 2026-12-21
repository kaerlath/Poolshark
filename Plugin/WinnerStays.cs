using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private bool lastObservedOwner;

    private void TrackRole()
    {
        int seat=online.Seat;
        if(seat==-2||(seat==lastObservedSeat&&online.Owner==lastObservedOwner)||!online.Connected||room.Length==0||token.Length==0) return;
        lastObservedSeat=seat;
        lastObservedOwner=online.Owner;
        var ticket=new SavedSeat(url,room,token,seat,online.Owner);
        watchTickets.RemoveAll(t=>SameRelay(t.Url,url)&&t.Table==room&&t.Token==token);
        if(seat>=0) seats.Remember(ticket);
        else
        {
            if(seats.Find(url,room)?.Token==token) seats.Forget(url,room);
            if(online.GuestId is not null)
            {
                watchTickets.Insert(0,ticket);
                if(watchTickets.Count>32) watchTickets.RemoveAt(32);
            }
        }
        ResetAim();
    }

    private void DrawWatcherActions()
    {
        if(!online.Connected)return;
        ImGui.TextDisabled("Spectating · read-only");
        if(frame is { Options.WinnerStays:true, Session.Challenges:{ } queue } current&&online.GuestId is { } own)
        {
            int i=Array.FindIndex(queue,g=>g.GuestId==own);
            ImGui.SameLine();
            if(ImGui.Button(i<0?"Challenge Winner":$"Leave queue · #{i+1}"))
                online.Send(new(i<0?"challenge":"cancel-challenge",current.Seq));
        }
        ImGui.SameLine();
        if(ImGui.Button("Leave Table"))
        {
            online.LeaveWatcher();
            pendingSeatCheck=null; lastObservedSeat=-2;
            room=token=""; showConnect=true; ResetAim(); RefreshLobby();
        }
    }

    private static void DrawStandings(SessionFrame session)
    {
        if(ImGui.SmallButton("Session scores")) ImGui.OpenPopup("Winner Stays session");
        if(!ImGui.BeginPopup("Winner Stays session")) return;
        AccentText("SESSION SCORES");
        var scores=session.Standings??[];
        if(scores.Length==0) ImGui.TextDisabled("Scores appear after the first rack.");
        if(ImGui.BeginChild("##sessionStandings",new(320,180),true))
            foreach(var score in scores)
            {
                bool duplicate=scores.Count(s=>string.Equals(s.Name,score.Name,StringComparison.OrdinalIgnoreCase))>1;
                ImGui.TextWrapped($"{score.Name}{(duplicate?$" · {score.GuestId[..6]}":"")}  ·  {score.Wins} W / {score.Losses} L");
            }
        ImGui.EndChild();
        AccentText("CHALLENGE QUEUE");
        var queue=session.Challenges??[];
        if(queue.Length==0) ImGui.TextDisabled("No challengers waiting");
        for(int i=0;i<queue.Length;i++) ImGui.TextWrapped($"{i+1}. {queue[i].Name}");
        ImGui.EndPopup();
    }
}
