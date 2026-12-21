using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private void TickReconnect(long now)
    {
        if(!onlineMode||showConnect||room.Length==0||token.Length==0)return;
        if(online.Connected)
        {
            reconnectAttempts=0;nextReconnect=0;
            return;
        }
        if(online.Connecting||!online.CanRetry||reconnectAttempts>=5)return;
        if(nextReconnect==0){nextReconnect=now+2000;return;}
        if(now<nextReconnect)return;
        reconnectAttempts++;
        nextReconnect=now+Math.Min(16000,2000*(1L<<reconnectAttempts));
        var current=seats.Find(url,room);
        // Always retry the same credential. An intentional spectator visit
        // must not silently replace the user's reserved player credential.
        var handle=pendingSeatCheck??(current?.Token==token?current:null)??new(url,room,token,lastObservedSeat,online.Owner);
        pendingSeatCheck=handle;
        string name=string.IsNullOrWhiteSpace(guestName)?characterLabel():guestName;
        online.Connect(url,room,token,true,name,online.Frame);
    }

    private void DrawConnectionRecovery()
    {
        if(!onlineMode||string.IsNullOrEmpty(room))return;
        var saved=seats.Find(url,room);
        bool stranded=online.Connected&&online.Seat<0&&saved is {Seat:>=0};
        if(online.Connected&&!stranded)return;
        if(!online.Connected)
        {
            ImGui.TextWrapped(online.ConnectionStatus);
            if(!online.Connecting&&reconnectAttempts>0&&reconnectAttempts<5&&online.CanRetry)
                ImGui.TextDisabled($"Automatically reconnecting · attempt {reconnectAttempts+1}/5");
        }
        if(stranded)ImGui.TextWrapped($"Your Player {saved!.Seat+1} seat is still reserved. You are currently watching.");
        var reconnect=saved??pendingSeatCheck;
        if(reconnect is null&&token.Length>0)reconnect=new SavedSeat(url,room,token,lastObservedSeat,online.Owner);
        if(reconnect is not null)
        {
            ImGui.BeginDisabled(online.Connecting);
            if(CyanButton(reconnect.Seat>=0?$"Reconnect Player {reconnect.Seat+1}##recovery":"Reconnect to table##recovery"))
                ConnectSeat(reconnect,true);
            ImGui.EndDisabled();
        }
    }

    private void DrawBoardSeatRecovery(TableFrame live,BoardGameView state)
    {
        if(state.Finished||live.Tournament||live.Guests is not { } guests||!online.Connected)return;
        var away=guests.Where(g=>g.Seat>=0&&g.Seat<state.SeatCount&&!g.Connected&&!state.Conceded[g.Seat]).ToArray();
        if(away.Length==0)return;
        ImGui.TextWrapped($"{(live.Session?.WaitingForPlayers==true?"Waiting for":"Disconnected players:")} {string.Join(", ",away.Select(g=>g.Name))}");
        if(online.Seat<0&&online.GuestId is { } own)
        {
            var spectator=guests.FirstOrDefault(g=>g.GuestId==own&&g.Seat<0);
            if(spectator is not null&&away.Any(g=>string.Equals(g.Name,spectator.Name,StringComparison.OrdinalIgnoreCase)))
                ImGui.TextWrapped("Ask the table owner to restore your reserved seat if you no longer have its ticket.");
        }
        if(!online.Owner)return;
        foreach(var reserved in away)
        {
            // The host must select the exact matching connected guest. Never
            // infer authority from a display name alone.
            foreach(var spectator in guests.Where(g=>g.Seat<0&&g.Connected&&string.Equals(g.Name,reserved.Name,StringComparison.OrdinalIgnoreCase)))
            {
                ImGui.PushID(spectator.GuestId);
                if(ImGui.SmallButton($"Restore {reserved.Name} · seat {reserved.Seat+1}"))ImGui.OpenPopup("Restore player seat");
                if(ImGui.BeginPopup("Restore player seat"))
                {
                    ImGui.TextWrapped($"Restore {spectator.Name} to player {reserved.Seat+1}? This replaces the old reserved ticket and keeps the game state.");
                    if(CyanButton("Restore seat"))
                    {
                        if(!online.Send(new("board-restore",live.Seq,TargetSeat:reserved.Seat,TargetGuestId:spectator.GuestId)))
                            boardError="Could not send the seat restoration.";
                        ImGui.CloseCurrentPopup();
                    }
                    ImGui.SameLine();
                    if(ImGui.Button("Cancel"))ImGui.CloseCurrentPopup();
                    ImGui.EndPopup();
                }
                ImGui.PopID();
            }
        }
    }
}
