# Poolshark 0.7

- Practice guides are chosen in Settings before the first practice shot. Rerack to change them. In a local match, choose Shot guides for both players before clicking Start rack. In an online match, the room creator chooses the setting before creating the table. It applies equally to both players, in every game and skill mode. The public listing shows the choice. Guides show the cue path and initial object-ball direction only, not the full path through later rebounds.
- Click the cloth for rough aim, then open Fine Aim. Drag the angle at 0.025 degrees per pixel or tap the on-screen minus/plus buttons for a 0.025-degree step. Closing the popup preserves the aim lock. This does not use Shift or arrow keys.
- The optional 60-second shot clock is a pre-game setting for local and online matches. A timed online room starts when both player seats are connected. It continues after a player disconnects, pauses while balls roll, includes ball-in-hand placement time, and gives a fresh minute at the next shot opportunity. Timeout passes the turn without granting a new ball in hand. Three successive timeouts by the same player on their own turns lose the rack. An accepted shot resets that player's timeout streak. Normal misses and fouls are not clock timeouts.
- Call Ball + Pocket uses a free break. No call or rail requirement applies. Missing or making a dry break passes the turn without ball in hand. A break scratch passes the turn with ball in hand. A break pot can keep the turn. Other game-mode break rules are unchanged.
- Twelve selectable cues include eight new combinations with contrasting grips, rings and inlays. Six table styles include distinct trim treatments such as wood moulding, geometric inlays, metal corner caps, and carbon accents. All styles preserve the same playable field, pocket sizes and physics.

## Install and test

Try the 0.7 plugin locally first. To enable online play, deploy the relay from the extracted **0.7** source between games. Both sides use poolshark.v4, and earlier clients cannot join the new relay.

```powershell
$wrangler = "$env:USERPROFILE\Documents\Codex\EventHorizon\relay\cloudflare\node_modules\.bin\wrangler.cmd"
& $wrangler deploy --config .\wrangler.jsonc
if ($LASTEXITCODE -eq 0) {
    Invoke-RestMethod 'https://poolshark-relay.kaerlath.workers.dev/health'
}
```

Health should report poolshark.v4 and configured true. Use the existing admin secret with the same Worker. Verify the lobby shows guides and clock, the clock starts after both players join, and a dry Call Ball + Pocket break does not grant placement. Compare Fine Aim against rough mouse aim and review the cabinet designs on the game display.

The API 15 client and relay compiled without warnings or errors. Automated rules, physics, in-process room, and Worker gateway tests passed. The new ImGui controls and cabinet designs have not been checked in a running client, and this version has not been deployed by this session. The repo.json is a candidate manifest, not evidence of a GitHub release.
