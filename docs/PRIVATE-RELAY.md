# Poolshark 0.3 private relay

## Same PC

1. Extract the **relay host** ZIP separately from the **plugin** ZIP. The host needs the ASP.NET Core 10 runtime (included in the .NET 10 SDK). In PowerShell, open the relay host folder and run:

   ```powershell
   .\Start-PoolsharkRelay.ps1
   ```

2. The script starts a loopback-only host at ws://127.0.0.1:5078 and creates a table. Keep that console open and use the displayed table ID and your assigned token. Share player tokens only with the intended players; the spectator token is read-only.
3. On the 0.3 plugin, open Poolshark, select **Join private table**, and enter the URL, table ID and token. Use **Connection → Connect / Reconnect** to reclaim the seat. A seat is held by its current connection until the server sees it disconnect. A rejoin gets a current snapshot, including shots still in progress.

## Across the internet

Use a host you control with ASP.NET Core 10 and a private HTTPS/WebSocket ingress. The plugin explicitly allows unencrypted WebSockets only on loopback. One option is a named Cloudflare Tunnel with its public hostname forwarding to http://127.0.0.1:5078 on the host. Start the relay there, then give players the wss:// hostname instead of the loopback URL. Keep the admin key private and restrict the table-creation endpoint to trusted callers. If your ingress uses a browser-only login, the current plugin cannot complete it.

- Cloudflare published application setup: https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/routing-to-tunnel/
- Cloudflare WebSocket support: https://developers.cloudflare.com/network/websockets/

No external host, tunnel or Durable Object is provisioned. This prototype deliberately runs the same C# rules and physics on an ASP.NET Core authority before attempting a separate Worker-compatible engine. The relay has no disk persistence: a restart clears all tables and tickets. One host supports up to 32 rooms and 18 connections per room (including the two seats). The plugin displays one remote table at a time. There is no public lobby or production hosting setup.

## Protocol and verification

Players send only cue inputs or a placement with the latest server sequence. Seat/turn, placement, phase, power, spin and stale revisions are validated on the host. Full authoritative position and rotation frames arrive at up to 30 Hz during shots, followed by the final board and ruling. Clients render that stream without re-simulating physics. A slow consumer can skip old snapshots. Reconnect replaces its board with the current frame. Physics and rules are never supplied by a shooting client. There is no client interpolation in this build.

- Plugin and relay compiled cleanly. Physics, rules and regression checks pass.
- The room-level integration check passed with two seats, multiple spectators, wrong-seat/stale/spectator rejection, a second isolated room, in-flight reconnect and identical final boards.
- The HTTP server reported listening locally. This workspace's socket restrictions (Windows socket error 10013) blocked the loopback client, so the real end-to-end WebSocket smoke test and the new ImGui connection panel have not been verified live here.
- Run in-process verification from the source directory:

  ```powershell
  dotnet run --project Checks -c Release -- room
  ```

- To test real WebSockets, start the relay DLL manually with a private POOLSHARK_ADMIN_KEY of at least 32 characters and --urls http://127.0.0.1:5078, then pass that same key from your test shell:

  ```powershell
  dotnet run --project Checks -c Release -- relay http://127.0.0.1:5078 $env:POOLSHARK_ADMIN_KEY
  ```

## Table tuning

The new graphite rails are paired with recessed pocket wells. The side has a 121 mm model mouth with a smaller center clearance for the ball. It only captures a ball headed out through the throat, not a nearby ball rolling along the cushion. Corners use a diagonal throat. These are deliberately simplified jaws, not a full rounded-jaw physics model. Regression checks cover a parallel pass, off-center rebound and direct side and corner pots.

Playing cloth rolling friction was tuned from .007 to .014. The test rollout for a ball already rolling at 1 m/s on uninterrupted cloth dropped from 10.31 m to 5.15 m. That is an isolated model comparison, not a measured regulation target or the distance of a real shot with cushion rebounds.
