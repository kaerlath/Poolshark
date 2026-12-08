# Poolshark 0.11.0 — Darts tester release

Open **Darts** for free practice and same-client, two-player 501. Point at the target, hold left mouse to anchor your aim, flick upward, then release. Sideways motion nudges the landing point and a soft or fast release increases spread. A tap or backwards release does not consume a dart. Right-click cancels an armed throw.

Practice shows the aim point and actual landing. Regulation is 2.37 m. The Short and Long presets change error sensitivity, not the clickable board size. **Mouse tuning** changes the pace calculation and saves the setting locally.

501 uses a traditional twenty-segment board, three darts per visit, bust rollback, and double-out. Pool rooms, the relay, and tournaments are unchanged. Online darts is not enabled in this release.

## Tester checklist

1. In Practice at **Regulation**, **1.00×**, aim ten throws at a large single and ten at treble 20. Check whether deliberate soft, fast, and sideways flicks get different feedback.
2. Resize the window and try Short and Long. Check the board stays usable and Long feels stricter.
3. Try local 501. Check that after three darts the other player takes over, a bust restores the visit's opening score, and the last dart must be a double.
4. Report the mouse model, DPI or sensitivity if known, game UI scale, and whether most attempted flicks came back soft, fast, clean, or cancelled. A screenshot of the pace feedback and your tuning value is useful. Note whether the flick moved your FFXIV camera.

Board and 501 reference: [WDF Playing and Tournament Rules, 20th edition](https://site.dartswdf.com/wp-content/uploads/2020/05/2018-02-28_WDF_Playing_and_Tournament_Rules_rev20.pdf). The throw model is a Poolshark implementation, not copied from an external game.
