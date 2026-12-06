# Poolshark 0.9.0 — Persistent Tables

Public tables now keep the room, seats, observers, settings, and running score across racks. At the end everyone seated can select **Ready for rematch**. The incoming rack waits for unanimous readiness, alternates the breaking side, and clears readiness when a seat disconnects. Reconnect with the original seat ticket and ready up again. A stopped rack does not award a win.

Select **Scotch doubles (2 vs 2)** while setting up a public room. The host is on Team 1, and joiners select an open team. Once all four seats are connected, the shooting side follows the normal eight- or nine-ball rules and partners alternate their side's shot opportunities. A missed shot or timeout passes play to the other side, and each side keeps its place in the partner rotation. A disconnected seat pauses new doubles shots and the clock until it is back. Click the watching count to see the names of connected observers.

Deploy the relay and publish the matching plugin between sessions. The format additions retain poolshark.v4, but old clients cannot play doubles or ready up for rematches. Session continuity applies inside the live room, not across relay restarts. The GitHub distribution script can also retry GitHub alone with `-GitHubOnly` after a successful relay deployment.

## Proposed next phase — tournaments

Start with organizer-run singles brackets for four or eight entrants. Use a tournament ID and a durable record separate from room state. Players register and check in before the organizer seeds the bracket. Each match has a first-to-N rack target and opens a linked room with reserved seats. The relay reports a finalized series result once, and the bracket advances the winner and assigns the next table without player input. Let spectators follow a bracket and jump to its live tables.

Offer single elimination first, then add a consolation bracket or double elimination for an explicit winners/losers path. Before enabling that second format, verify missed check-ins, forfeits, reconnects, repeat result reports, and tournament recovery after a relay restart. Ordinary public rematches should not affect bracket results.
