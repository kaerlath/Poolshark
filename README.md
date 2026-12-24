# Poolshark

Poolshark is a collection of local and online games for Dalamud API 15 (.NET 10). Open `/pool` or `/poolshark` for pool, darts, bowling, poker and board games. See the [game guide](HELP.md) and [0.26.0 tester notes](docs/RELEASE-0.26.0.md).

## Try the development build

Extract the entire plugin archive to a folder you control. Add the extracted Poolshark.dll to Dalamud’s development plugin locations. Keep the accompanying files and folders together. Use the matching relay for multiplayer testing.

In **Practice**, move the mouse to aim and click to lock. Right-click to unlock. Adjust power, English and lift before shooting. Use **Retry shot** to try a different approach from the same position. To play with opponents, choose **Play computer**, **Local Match** or **Public Lobby**.

## Build and verify

Run from this directory with .NET 10 and an API 15 Dalamud install. Set DALAMUD_HOME to the exact installed release directory if the SDK's default Hooks/dev path is not the target release.

```powershell
dotnet build Plugin/Poolshark.csproj -c Release
dotnet run --project Checks/Poolshark.Checks.csproj -c Release
dotnet run --project Checks/Poolshark.Checks.csproj -c Release -- pool-upgrade
dotnet run --project Checks/Poolshark.Checks.csproj -c Release -- pool-playthrough
dotnet run --project Checks/Poolshark.Checks.csproj -c Release -- room
dotnet run --project Checks/Poolshark.Checks.csproj -c Release -- tournament
```

See docs/UPSTREAM.md for upstream review and reproducible parity checks, docs/RELAY.md for the proposed relay and acceptance gates, and docs/VERIFICATION.md for scope and benchmark results.

## License

GPL-3.0-only. See LICENSE and NOTICE. The matching source archive contains the corresponding source for the development build, including build and verification instructions. Do not distribute a binary without satisfying the GPL's corresponding-source requirements.


