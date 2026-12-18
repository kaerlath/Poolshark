using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Poolshark;

internal sealed class HelpWindow
{
    public bool Visible { get; set; }
    private const string Upstream="https://github.com/tailuge/billiards";
    private const string Revision="02947354d1fb1510c0f94426ed265167f7fa7922";

    public void Draw(PoolFonts fonts)
    {
        if(!Visible) return;
        using var readable=fonts.Readable?.Push();
        var view=ImGui.GetMainViewport().WorkSize;
        float unit=ImGui.GetFontSize()/16;
        ImGui.SetNextWindowSize(new Vector2(Math.Min(680*unit,view.X*.94f),Math.Min(580*unit,view.Y*.90f)),ImGuiCond.FirstUseEver);
        bool open=Visible;
        bool shown=ImGui.Begin("Poolshark Help###PoolsharkHelp",ref open);
        Visible=open;
        try
        {
            if(!shown || !ImGui.BeginTabBar("##poolshark-help")) return;
            Tab("Controls",Controls);
            Tab("Games & rooms",Games);
            Tab("Appearances",Styles);
            Tab("Credits",Credits);
            ImGui.EndTabBar();
        }
        finally { ImGui.End(); }
    }

    private static void Tab(string name,Action draw)
    {
        if(!ImGui.BeginTabItem(name)) return;
        try { draw(); }
        finally { ImGui.EndTabItem(); }
    }

    private static void Line(string title,string text)
    {
        ImGui.TextUnformatted(title);
        ImGui.PushTextWrapPos(0);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
    }

    private static void Controls()
    {
        Line("Commands","/pool or /poolshark toggles the table. Add help to open this window, or end to close an online table you created. End asks for confirmation.");
        Line("Mouse aim","Move over the table to aim. Left-click to lock or unlock. Right-click the table to unlock. Aim from farther away for less sensitivity.");
        Line("Fine Aim","Locks your current angle. Drag left/right for 0.025 degrees per pixel, or click the minus and plus buttons to nudge by 0.025 degrees. Done keeps your aim locked. No movement keys required.");
        Line("Power, English, Lift, Shoot","Set the shot speed, open the enlarged cue ball to place the tip, or raise the cue. Lift plus side English can curve a shot on the cloth. It does not make the ball jump. Shoot takes the shot; accepted shots reset power to 60%, English to center, and Lift to zero.");
        Line("Rack, Place cue, Ball Return","Rack resets practice or starts a new local setup. Place cue lets you move the cue ball in practice or when the rules grant ball in hand. The tray shows object balls in pocketing order. Respotted balls are removed from it.");
    }

    private static void Games()
    {
        Line("Practice, Local Match, Public lobby","Practice is free play. Local Match is two players sharing one client. In Public lobby, choose a game, skill, and table style before creating a table. Join takes an open seat. Spectate is read-only.");
        Line("Eight-ball","Slop accepts legal pots without a call. Call the 8 pocket adds a pocket call on the eight. Call Ball + Pocket requires both on ordinary shots. Missing the call passes the turn, not ball in hand. If you start the shot on the 8, a cue-ball scratch loses the rack even when the 8 stays up. The break is a free shot in Call Ball + Pocket; a scratch on the break still grants ball in hand.");
        Line("Nine-ball","Hit the lowest ball first. A legal nine wins, even in a combination. After a legal break, a push-out lets the opponent take the next shot or pass it back.");
        Line("Play computer","Open Practice and select Play computer. Choose the game, computer skill, and guides independently. The computer uses ordinary local match rules. Skip thinking delay removes the visible aiming pause.");
        Line("Shot guides","Limited shows a short cue line with no ghost ball or projected object-ball path. Full shows the first contact and outgoing directions. Off hides the guide. Choose the same setting for both sides before starting a match or creating a room. In practice, choose before shooting or rerack to change it.");
        Line("60-second clock","A timeout passes the turn. Three consecutive timeouts by the same side lose the rack. The clock pauses while balls roll.");
        Line("Reconnect","Open Connection and reconnect to your seat while its room still exists. A relay restart can expire the room.");
    }

    private static void Styles()
    {
        Line("Dice & felt","Open Appearances, then Dice & Felt. Choose a finish and tray color, and use Test Roll to preview them. Every dice game uses the same saved preferences.");
        Line("My cue","Open Appearances, then Cues. Other players and spectators see your cue while you aim. All designs have the same physics.");
        Line("Practice table","Open Appearances, then Tables, to preview and select the finish and trim on your own practice table.");
        Line("Match table","Choose the table style before the local rack starts or when creating an online room. Graphite, Tournament Blue, Walnut, Art Deco, Heritage, and Carbon change colors and cabinet details, not the playing dimensions or pockets.");
    }

    private static void Credits()
    {
        Line("Poolshark for Dalamud","Plugin author credit: Lynnaes Krasikaz.");
        Line("Upstream billiards physics: tailuge","Poolshark adapts cue strike, elevation and spin, cloth friction, collision throw, and cushion calculations from tailuge/billiards. The original TypeScript also supplies reference outputs for the C# verification tests.");
        Line("License and source","The upstream project is GPL-3.0. Poolshark ships the license and attribution notices with its corresponding source. The native interface, local rules presets, relay, and icon are Poolshark additions.");
        ImGui.TextWrapped($"Reference revision: {Revision}");
        if(ImGui.Button("Copy upstream project URL")) ImGui.SetClipboardText(Upstream);
    }
}


