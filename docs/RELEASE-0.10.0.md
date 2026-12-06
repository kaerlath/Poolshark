# Poolshark 0.10.0 — After Hours Tournaments

Open **Tournaments** from the main window. Create a four- or eight-player singles event, choose eight-ball or nine-ball and select single or double elimination. Registration closes and the bracket is shuffled automatically when all spots are filled. Matches are one rack. Click **Take your assigned seat** for each new match. Only the assigned participant gets a seat ticket. The rest of the lobby can watch.

The relay records rack winners and assigns the next pairings. Double elimination includes a losers' bracket and a grand-final reset if the previously undefeated finalist loses the first final. Each tournament rack picks its breaker randomly. A player can confirm a forfeit between shots. The organizer can cancel an unfinished tournament.

Regular local and online setup now offers alternate breaks, a fixed breaker, or a fresh random choice each rack. For Scotch doubles, the choice specifies the breaking team, and partners still rotate. The match-feed panel shows the latest events first, including pots, fouls, turn changes, timeouts and wins. A winner announcement appears on the table.

Deploy the matching Cloudflare relay and GitHub tester build between sessions. Entrant tickets are saved in the local plugin configuration so a restarted client can reopen the bracket and reclaim its assignment while the relay is still running. A relay restart does not recover its bracket. There is no automatic no-show ruling. A live tournament expires after four hours without a completed match.
