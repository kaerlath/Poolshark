using Dalamud.Bindings.ImGui;
using Poolshark.Core;

namespace Poolshark;

internal sealed partial class TableWindow
{
    private void DrawDoublesSeatControls(TableFrame current)
    {
        if (!online.Connected)
            return;

        if (online.Seat >= 0)
        {
            ImGui.BeginDisabled(current.Moving);
            if (ImGui.SmallButton("Stand up##doubles"))
                online.Send(new("doubles-stand", current.Seq));
            ImGui.EndDisabled();
            if (ImGui.IsItemHovered() && online.Owner)
                ImGui.SetTooltip("Stand up to spectate. Another player takes over as host.");
            return;
        }

        if (online.Seat != -1 || online.GuestId is null || current.Guests is not { } guests)
            return;

        for (int seat = 0; seat < current.Options.SeatsRequired; seat++)
        {
            if (guests.Any(guest => guest.Seat == seat))
                continue;

            if (ImGui.SmallButton($"Join Team {seat % 2 + 1} · Seat {seat / 2 + 1}##doubles-{seat}"))
                online.Send(new("doubles-sit", current.Seq, TargetSeat: seat));
        }
    }
}
