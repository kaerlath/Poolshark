# Poolshark 0.6

## Trying the changes

- In Practice, use Settings → Practice shot guides. A line previews the cue ball up to its first contact or cushion, including on-cloth curve. After object-ball contact, short lines show the predicted departure directions. They do not promise an eventual pocket or show the route after later rebounds. This setting is saved and never sends guides to competitive players or spectators.
- Lift is cue elevation in degrees. Try 45–55 degrees, moderate power, and place the tip well left or right in English. Switch sides to see the curve reverse. The elevation port uses the upstream strike model: horizontal speed is reduced and the spin axis is tilted, letting the cloth turn the cue ball. This is a flat-table massé-style swerve, not a full 3-D jump or table-impact model. Lift, English and power reset on accepted shots.
- Settings → My cue saves one of Maple, Ebony, Rosewood or Azure. For an online table, the client sends the cue style ID when joining and while aiming. The server checks the ID and broadcasts it along with aim. Other players and spectators see the active shooter's selected cue, heading, and elevation before a shot. No user-provided asset files are transferred. Cue style does not affect physics.
- Settings → Practice table previews the available cloth and rail styles locally. When creating a public room, choose Graphite, Tournament Blue or Walnut under Table style. The server fixes that theme for the room and includes it in all snapshots; it affects visuals only.

## Deploy and verify

Client and relay both use poolshark.v3. Update the relay between games before updating online testers. From this extracted source folder on the machine with Docker and the authorized Cloudflare login:

```powershell
$wrangler = "$env:USERPROFILE\Documents\Codex\EventHorizon\relay\cloudflare\node_modules\.bin\wrangler.cmd"
& $wrangler deploy --config .\wrangler.jsonc
if ($LASTEXITCODE -eq 0) {
    Invoke-RestMethod 'https://poolshark-relay.kaerlath.workers.dev/health'
}
```

Health should report poolshark.v3 and configured true. Load Poolshark 0.6.0 on the clients. Test a Golden/Walnut or Tournament Blue room with two distinct cue styles and a spectator. Try a flat shot, a raised shot with left English, and the same shot with right English. The previous v0.5 clients cannot join the v0.6 relay. No admin-secret change is required for an already configured Worker. The GitHub repo.json included here is a candidate manifest, not evidence the release has been published.

Verification: API 15 build succeeded with zero warnings or errors. Thirteen upstream fixtures passed, including three elevated strikes run against pinned upstream TypeScript. Practice checks cover a non-mutating first-contact guide and actual mirrored swerve. In-process relay checks cover host theme, guest cue selection, spectators receiving aim, spectators being unable to send aim, and shot acceptance without cosmetic aim changing the revision. The new version has not been deployed or tested in a running FFXIV client.
