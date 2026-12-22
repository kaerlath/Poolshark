using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private void DrawBoardLobby(TableFrame live,BoardLobbyFrame lobby)
    {
        var session=live.Session!;
        DisplayHeading(live.Options.GameLabel);
        AccentText($"WAITING ROOM · {lobby.Connected}/{lobby.Capacity} connected players");
        ImGui.TextWrapped($"Minimum {lobby.Minimum} players. Only connected, seated players will enter the game.");
        if(online.Seat<0)DrawWatcherActions();
        var guests=live.Guests??[];
        for(int i=0;i<lobby.Capacity;i++)
        {
            ImGui.PushID(i);
            var guest=guests.FirstOrDefault(g=>g.Seat==i);
            ImGui.TextUnformatted($"{i+1} · {(guest is null?"Open seat":guest.Name+(guest.Connected?"":" (away)"))}");
            if(guest is null&&online.Seat<0)
            {
                ImGui.SameLine();
                ImGui.BeginDisabled(!online.Connected);
                if(CyanButton("Take seat"))online.Send(new("board-sit",session.Rack,TargetSeat:i));
                ImGui.EndDisabled();
            }
            ImGui.PopID();
        }
        if(online.Seat>=0)
        {
            ImGui.BeginDisabled(!online.Connected);
            if(ImGui.Button("Stand up"))online.Send(new("board-stand",session.Rack));
            ImGui.EndDisabled();
        }
        ImGui.Separator();
        if(online.Owner)
        {
            ImGui.BeginDisabled(!online.Connected||lobby.Connected<lobby.Minimum);
            if(CyanButton($"Start Game · {lobby.Connected} players"))online.Send(new("board-start",session.Rack));
            ImGui.EndDisabled();
        }
        else ImGui.TextWrapped("Waiting for the host to start the game.");
        if(online.Rejected>0)ImGui.TextWrapped(online.ConnectionStatus);
    }
}
