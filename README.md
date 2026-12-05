# Poolshark

Poolshark is an offline billiards practice and local two-seat eight-ball prototype for Dalamud API 15 (.NET 10). It draws in a native resizable ImGui window. It does not modify the FFXIV world. A private relay can be started separately. See docs/PRIVATE-RELAY.md.

## Try the development build

Extract the build archive into a directory you control. In Dalamud's development plugin settings, add the extracted Poolshark.dll as a dev plugin location. Keep Poolshark.Core.dll and Poolshark.json beside it. Load the plugin and toggle the table with either /pool or /poolshark. This build was compiled against installed release 15.0.4.2-2-g59e118198. It has not been loaded in a running FFXIV client.

Resize using the window edge. Move the mouse over the table to aim, left-click the table to lock that angle, and tap the left/right arrows to trim it. Hold Shift for 0.025-degree nudges (ordinary locked nudges are 0.15 degrees). Right-click the table to unlock. Change Power, drag the cue-ball dot to set spin, and click Shoot. Right-click the spin dot to center it. Rack resets the table. Place cue allows legal repositioning between shots and after a scratch. There is no score, turn enforcement, or foul adjudication in practice. For local turn-taking, select **Local 8-ball** in the header. See docs/LOCAL-8-BALL.md for the house rules and verification.

The cloth uses a 100 × 50 inch cushion-nose surface and regulation 2¼-inch balls. Ball diameter is exactly 2.25% of the long side, so balls are about 27 px at a 1,200 px playing width. The canvas grows to fit available height and width, preserving 2:1 cloth proportions. The first view targets up to 1320 × 795 ImGui units at a reference 16 px font and scales down to the work area. Rendering includes an aim ray, ghost-ball contact point, drawn cue, dark green felt, wood rails, gold markers, and an animated pocket sink. It uses no imported art.

## Build and verify

Run from this directory with .NET 10 and an API 15 Dalamud install. Set DALAMUD_HOME to the exact installed release directory if the SDK's default Hooks/dev path is not the target release.

```powershell
dotnet build Plugin/Poolshark.csproj -c Release
dotnet run --project Checks/Poolshark.Checks.csproj -c Release
```

See docs/UPSTREAM.md for upstream review and reproducible parity checks, docs/RELAY.md for the proposed relay and acceptance gates, and docs/VERIFICATION.md for scope and benchmark results.

## License

GPL-3.0-only. See LICENSE and NOTICE. The matching source archive contains the corresponding source for the development build, including build and verification instructions. Do not distribute a binary without satisfying the GPL's corresponding-source requirements.


