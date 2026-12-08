# Poolshark 0.12.0 — Competitive darts

Create a public room or tournament and select **Darts 501** under **Discipline**. Competitors play from their own clients. Rooms use three darts per visit, bust rollback, and double-out. The host locks Short, Regulation, or Long at setup. Local darts and mouse tuning remain available.

The client submits the measured flick, not a landing point or score. The relay validates the turn and throw, calculates the landing and score, and sends the same result to both players and spectators. Players can reconnect to their seats and resume the visit. Public rooms support another leg without recreating the room, and optionally Winner Stays. Darts tournaments support 4, 8, and 16 players, single or double elimination, with one 501 leg per bracket match.

Deploy both the Cloudflare relay and GitHub tester build. Use 0.12.0 on both playing clients and the spectator. Open a fresh room after rollout.

## Competitive tester checklist

- Create a public **Regulation** room. Join from a second client and spectate from a third. Confirm each throw has the same score, landing, remaining total, and next thrower on all clients.
- Try deliberately soft, fast, and sideways flicks at **1.00×**. Report mouse model, DPI if known, UI scale, and any tracking or camera issues.
- Disconnect and reconnect mid-visit. Confirm the remaining darts and totals are preserved. After a checkout, ready up for another leg.
- Run a four-player darts tournament. Confirm the bracket advances only after the 501 result or a forfeit. Test the larger bracket only after the first room-and-bracket smoke test passes.
