# Poolshark 0.19.3 tester release

Skyline Express now shows open routes as thin segmented fleet-card colors. Claimed routes use a thicker continuous captain color with a numbered owner marker. Captain colors and numbers are consistent for all players and spectators: Cyan, Coral, Gold, Violet, and Emerald. Hovering over a claimed route shows its owner; the selected-airway details and captain standings use the corresponding color.

Test routes with various fleet lengths, adjacent parallel routes owned by different captains, overlapping routes, and from a spectator window. Captain colors are assigned by seat. Route scoring and the relay protocol are unchanged.

Release compilation and existing board-game regression checks passed. In-game visual verification remains pending. If the 0.19.2 relay is already deployed, use -GitHubOnly to publish the client update.
