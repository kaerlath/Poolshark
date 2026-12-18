# Poolshark development rules

- Every game that rolls dice must use the existing DiceMaster-derived `Plugin/DiceMotion.cs` animation and the shared pip-based `DrawTrayDie` renderer. This applies to existing and future games and to human, computer, and relay-driven rolls, including spectator views.
- Show a visible toss, bounce, rotation and settled face. Use the existing dice skins and tray styling where appropriate. Avoid presenting a bare numeric roll as the only feedback.
- Resolve gameplay dice with the authoritative game engine's unbiased RNG. The shared animation presents the accepted result, and its randomness must never decide or change the outcome. For online play, show the relay's accepted roll on all clients. Let the animation finish before enabling roll-dependent local actions or advancing a local CPU turn.


## Crystal Kings (American checkers / English draughts)

Implement mandatory captures. If any capture is available, ordinary moves are illegal. Once a jump begins, lock the turn to that piece and require each subsequent available capture until the sequence is complete. If an uncrowned piece reaches the king row, crown it and end its turn immediately. Do not allow a captured piece to be jumped twice within a sequence. Reference WCDF rules 1.15–1.21: https://wcdf.net/rules/rules_of_checkers_english.pdf.
