# Local eight-ball in 0.2.0

Select **Local 8-ball** in the Poolshark header. Two people take turns at the same computer. Practice is a separate table and keeps its own layout while the window is loaded. Rack restarts the selected table.

These are explicit house rules, not WPA rules. A break needs an object-ball pot or four distinct object balls reaching a rail after contact. The eight respots if potted on the break. A legal shot that pockets just one group on an open table assigns that group. Mixed pots leave the table open. Fouls pass the turn and require cue placement before shooting resumes. Once your group is cleared, select **Call 8** before shooting it. This declares the ball only, not a specific pocket. An early, undeclared or scratched eight loses.

The simulator records contacts, cushions and pockets by fixed tick. The rule evaluator consumes that record and the pre-shot board, independently of ImGui. Events within a tick follow stable solver order, not a globally sorted sub-tick timeline. This is a local validation step, not a cross-runtime replication contract. The relay still needs canonical snapshots, a supported deterministic execution/playback path, authentication, and reconnect handling.

Release API 15 compile: zero warnings/errors. Automated results: 10 upstream fixtures, 600 collision checks, practice and rotation checks, 13 eight-ball scenarios, and a real simulated miss/placement/next-shot flow. 32-break headless benchmark: 13.527 ms median, 19.416 ms p95 per complete shot. ImGui drawing and live FFXIV are not measured. The new mode still needs an in-game smoke test.
