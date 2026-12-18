# Poolshark 0.19.1 testing

The Bright Trial now displays the shared DiceMaster rolling die in a movement tray. Rolls use the selected Five Dice skin and felt. The motion is seeded consistently for all clients from the accepted roll revision, and movement choices appear after the die settles. CPU-opponent moves wait for the animation. The actual roll remains the authoritative engine result.

Test a normal roll with each die finish, both solo computer play and online play. Confirm spectators see the same rolled face, movement highlights appear after the animation, and a reconnect shows the current roll without changing it.

This release changes the client presentation. The 0.19.0 relay is compatible; use -GitHubOnly if it is already deployed. Otherwise run the full distribution command.

Release compilation, board-game regression checks and multiplayer-view dice checks passed. In-game visual testing remains pending.
