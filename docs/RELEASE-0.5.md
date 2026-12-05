# Poolshark 0.5 rules and table update

## Create a game

Use the Game and Skill menus when you create a public table. The list shows the game and mode next to the title. Local match mode also lets you configure a new rack before breaking. Nine-ball uses a single Standard mode because its ordinary rules do not require calling pockets.

- Eight-ball, Slop: any legal own-group pot keeps your turn. A legal eight wins in any pocket; no call required.
- Eight-ball, Call the 8 pocket: ordinary shots work like Slop. When eligible for the eight, choose one of the six pockets before shooting. The selected pocket has a gold outline. A potted eight in the wrong pocket loses the rack.
- Eight-ball, Call ball + pocket: choose both the eligible object ball and the pocket before shooting. A legal shot missing its declared result passes the turn but is not itself a foul. Incidental balls stay down. The called ball assigns its group on an open table when legally potted. An early or wrong-pocket eight loses the rack.
- Nine-ball, Standard: diamond with the 1 at the apex and the 9 centered on the foot spot. Place the cue ball behind the head string before breaking. Contact the lowest ball first; any legally potted ball can keep your turn, and a legal nine wins even on a combination. Scratches and other fouls give ball in hand. The nine respots if potted on a foul or push-out. The player after a legal break can choose a push-out, then the opponent can take the shot or pass it back. Three consecutive fouls lose the rack; the player foul counts are displayed. Poolshark uses the four-object-balls-to-a-rail dry-break requirement. The optional/tournament-specific three-ball head-string break overlay, referee procedures, lag, and tournament race/alternating-break formats are not implemented. This is a single-rack house implementation, not a claim of full WPA tournament conformance.

Rules reference: https://wpapool.com/wp-content/uploads/2026/01/2026.01.02-WPA-Rules.pdf#page=22

## Table and controls

The tray reads left to right from first potted ball to last. Scratches don't put the cue ball in the tray, and a respotted ball leaves it. Click English to open the larger ivory cue ball and click or drag to set the tip. Center resets the marker. Accepted shots reset power to 60% and English to dead center. A rejected shot does not reset the controls.

The table keeps the 2¼-inch ball size and 100 × 50-inch cushion-nose dimensions. The rails are wider visually and taper toward the jaws. The corner mouth reference is 4½ inches. Corner entry remains a simplified two-dimensional capture model, not a simulation of full curved jaw faces or shelf depth. Side-pocket capture is unchanged.

## Test and deploy

The plugin and the Cloudflare relay must both be updated. Both use poolshark.v2; 0.4 clients cannot join a 0.5 relay. Deploy between games. From the extracted 0.5 source directory, in the terminal that already has the Cloudflare sign-in and Docker engine:

```powershell
$wrangler = "$env:USERPROFILE\Documents\Codex\EventHorizon\relay\cloudflare\node_modules\.bin\wrangler.cmd"
& $wrangler deploy --config .\wrangler.jsonc
if ($LASTEXITCODE -eq 0) {
    Invoke-RestMethod 'https://poolshark-relay.kaerlath.workers.dev/health'
}
```

Health should read poolshark.v2 and configured true. No new admin secret required if the same service is already configured. Load the 0.5 DLL and try a local game first, then test an online table with two clients. Test a missed called pocket, a 9-ball combination and a push-out, then confirm the tray and the reset on both clients. The engine and room tests passed and the API 15 build compiled cleanly. The new in-game visuals and production relay upgrade were not verified here. The packaged repo.json points to v0.5.0 and is only usable after that release asset is public.
