# Poolshark 0.19.2 tester release

The Bright Trial now awards a category seal for a correct answer at any question space, including crossroads. A category seal can only be earned once. Incorrect answers do not award seals. Collect all six and reach the Grand Trial to win by answering the final question correctly.

The last answer and seal earned notice remain visible during the next roll. CPU opponents now pursue uncollected categories throughout the board.

Update both the relay and client with Distribute-Poolshark.ps1. The authoritative relay must be on this version to award seals according to the updated rules. Existing games from the older deployment should be restarted.

Release compilation passed. Targeted tests covered ordinary and crossroads seal awards, repeat categories, wrong answers and persistent public notifications. Ten randomized full-game and award checks passed, along with the existing board-game regression suite. In-game visual testing remains pending.
