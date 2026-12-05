# Poolshark 0.7.2 reconnect update

When a socket drops but the room survives, use Reconnect Player 1 or Reconnect Player 2 directly below the table or on its public lobby row. This uses the original player ticket instead of asking for a new guest seat. Spectating no longer overwrites that ticket. Tickets are remembered for the current plugin session, not after closing the game or unloading the plugin.

An explicit reconnect with the authenticated player ticket may replace its stale WebSocket. The old socket loses command authority immediately and cannot remove the replacement seat when its cleanup finishes. A spectator or different guest cannot claim that seat. If the original room vanished after a relay restart, the client reports that it expired rather than claiming to reconnect. This does not add durable room recovery.

Deploy from this source bundle between games, in a terminal with Docker and your Cloudflare login:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Deploy-Poolshark-Relay.ps1
```

If Windows blocks the script, run Unblock-File .\Deploy-Poolshark-Relay.ps1 first. The matching relay includes the diagnostics update and continues using poolshark.v4. The old running container may use the previous image until it stops. After old test rooms are finished and its idle stop completes, create a new table and check the container starts with the new image. Install the 0.7.2 plugin for both testers before checking the improved flow.

To test with a second player, disconnect them mid-shot without ending the room, have them spectate, then use their Reconnect Player button. They should return as the original player and see the current board. The real-socket check in the source additionally keeps the old socket open on purpose. Local automated room tests, API 15 build and Worker gateway tests passed. Live Cloudflare and in-game reconnect have not been verified with this version.
