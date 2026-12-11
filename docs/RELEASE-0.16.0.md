# Poolshark 0.16.0 — multiplayer Hold'em

Create a casual Hold'em room from Public Lobby. Set an optional number of
online bots, whose skill levels are privately mixed. A spectator can click
an empty chair or reserve a CPU chair for the next hand. Players can stand
up to spectate without leaving the room.

Create a Hold'em tournament under Tournaments. Set the field size from 2
to 50. Registration closes when full. Each entrant starts with 2,000 play
chips and no refills. At 50 entrants the field opens at five tables of ten.
Tournament tables finish their active hands before the next round is dealt.
Blinds start at 10/20 and double every five rounds. Busted entrants can
watch. The relay consolidates tables as players bust and transfers each
surviving stack. Spectators at closed tables follow by private redirects.
Once ten or fewer remain, the final table plays down to one champion.

Test transfers on a small event before running a 50-player event. Both the
client and the Cloudflare relay need this release.
