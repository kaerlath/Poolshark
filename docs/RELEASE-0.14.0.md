# Poolshark 0.14.0 — competitive ten-pin bowling

Public Lobby → Create public table → Bowling. Choose 2, 3, or 4 singles
players, or team play (2v2 or 4v4). Each bowler has a full ten-frame card.
A bowler finishes the frame before the next seat bowls. In team rooms the
seating order alternates teams and the individual totals are added together.
The game waits until all required seats connect. Spectators can watch the
ball and pins replay and players can reconnect to their reserved seats.
Ready up together for a rematch. A tie is a draw in regular rooms.

Tournaments → Create → Bowling. The existing 4-, 8-, and 16-player single-
and double-elimination brackets use head-to-head ten-frame matches, with a
random first bowler. A tie creates a fresh match rather than eliminating
either player. Team rooms are available in the public lobby, not brackets.

Deploy the matching relay before distributing the client. Test singles,
both team sizes, a spectator, and reconnecting during a roll. Run a small
bracket and check that only the relay-confirmed winner advances.
