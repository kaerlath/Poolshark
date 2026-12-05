# Verification record

2026-12-04, local Windows host, .NET SDK 10.0.302, Release configuration.

- Upstream checkout 02947354d1fb1510c0f94426ed265167f7fa7922.
- Built using Dalamud.NET.Sdk 15.0.0 and installed release 15.0.4.2-2-g59e118198. Zero warnings and errors. The generated manifest declares API 15. The official version table lists API 15 as the Release channel and the official SamplePlugin also uses SDK 15.0.0.
- 10 translated physics fixtures pass (maximum component difference 6.66e-15 in this run; acceptance threshold 2e-6).
- Local headless checks pass for regulation scale, rack, aim, legal and illegal inputs, head-on break motion, repeatable same-process final state, short rail rebound, side pocket scratch and cue replacement.
- 32 varied full-rack breaks, five warmups. Headless whole-shot physics wall time was 2.860 ms median, 3.917 ms p95 and 14.992 ms max, across 2803–6783 ticks per shot. For batches of up to eight simulation ticks, p95 was 0.0056 ms and max was 12.1614 ms. These numbers include host timing noise. They exclude ImGui drawing, FFXIV and all networking, and do not establish an in-game frame-rate target.
- FFXIV was not running. In-game load, alias handling, resizing and clipping, responsiveness and the look of the table still need a live smoke test. Try 1080p and high DPI, resize and reopen, test both aliases, lock and trim shots, verify power and spin, break, scratch and unload/reload. Neither cross-platform determinism nor a deployed relay has been verified.

Official references:
- https://dalamud.dev/versions/
- https://github.com/goatcorp/SamplePlugin/blob/master/SamplePlugin/SamplePlugin.csproj

## 0.1.1 practice update

- Replaced the short aim marker with a tapered 58-inch cue drawn at table scale. The window still clips the part of the cue that extends beyond the table frame.
- Ball markings now rotate with simulated angular velocity. Stripes turn around the ball, number spots move across the surface, and the cue ball has small tracking dots. Cloth slip is still part of the simulation.
- For isolated overlaps within a tick, the contact solver now uses the first-touch normal and advances the pair through the remainder of the tick using post-impact velocities. Packed contacts still use bounded overlap resolution.
- The 10 upstream fixtures and practice checks passed. Added 600 collision energy and momentum checks, gentle head-on transfer, separating-pair rejection, glancing contact, and rotation checks.
- This release built with zero errors and warnings. The 32-break headless benchmark (including orientation updates, excluding drawing) was 15.232 ms median and 36.267 ms p95 per complete shot. The p95 for batches of up to eight ticks was 0.0580 ms. In-game rendering has not been verified for this update.
- No elevation, masse, or jumping yet.
