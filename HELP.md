# Poolshark help

**Dalamud plugin author: Lynnaes Krasikaz**

## Open and aim

| Command or control | What it does |
| --- | --- |
| /pool or /poolshark | Open or close the Poolshark table. |
| /pool help or /poolshark help | Open the in-game help window. The **Help** button does the same thing. |
| /pool end or /poolshark end | Ask to end the current online table you created. Closing it discards the rack and disconnects everyone. |
| Move on the table | Point the cue. Aim with the pointer farther from the ball to reduce sudden angle changes. |
| Left-click the table | Lock or unlock the rough aim. |
| Right-click the table | Unlock aim. |
| Fine Aim | Lock the current direction and open a mouse-only trim popup. Drag at 0.025° per pixel, or use the −/+ buttons for 0.025° nudges. Done keeps the lock. |
| Power | Set the speed of the next shot. |
| English | Open the large cue-ball picker. Click or drag to place the cue tip, use **Center** to clear the offset, then click **Done**. Vertical offset controls draw/follow and horizontal offset controls side spin. |
| Lift | Elevate the cue. Try moderate power, side English and 45–55° of lift for a massé-style curve. The current model keeps the ball on the cloth and does not simulate jumps. |
| Shoot | Take the shot. Accepted shots reset power to 60%, English to center, and Lift to zero. |
| Rack / Ready for rematch | Reset practice, return a local match to setup, or vote to play another rack at the same public table. |
| Match feed | Review recent shots, rule events, turns and winners. |
| Place cue | In Practice, reposition the cue ball. In matches, available only when the rules grant placement. |
| Ball Return | Shows object balls in potting order. Respotted balls leave the tray, and scratches do not add the cue ball. |

## Choose a game

- **Practice** is free play. Choose the guide setting before your first shot or use **Rack** to unlock the setting again.
- **Play computer** in Practice opens any of the five pool games with Beginner, Intermediate, or Advanced opponents. Set guides separately and optionally skip the visible aiming pause.
- **Darts** opens free practice or local two-player 501. To play online, choose **Darts 501** as the discipline when creating a public room or tournament. Aim, hold left mouse, flick upward, and release. A click without a flick cancels. Try **Mouse tuning** if throws consistently read too soft or fast.
- **Local Match** lets players share one client. Choose a game, skill level, table style, guides, and clock before clicking **Start rack**.
- **Public lobby** lists tables, game and skill, occupied seats, and whether guides and a clock are enabled. Pick an editable guest name and table title to create a room. **Join as player** takes an available seat. **Spectate** is read-only. Reconnect with the same ticket while your room still exists. Don’t share a seat ticket except with its intended player. A relay restart can expire rooms.
- **Eight-ball Slop** allows eligible legal pots without a call. **Call the 8 pocket** requires selecting the pocket for the eight. **Call Ball + Pocket** requires the ball and pocket on ordinary shots. Missing a call passes the turn without awarding ball in hand. The break in this mode is free; a dry break does not give ball in hand, but a scratch does.
- **Scratch on the 8** loses the rack in all eight-ball modes if you were already on the 8 when the shot began, even if the 8 stays on the table.
- **Nine-ball Standard** requires first contact with the lowest ball. A legal nine wins, including a combination. An eligible push-out lets the other player take the shot or pass it back.
- **10-ball** requires first contact with the lowest ball. After the break, call the ball and pocket unless you push out. An early 10 returns to the table. Win by calling and sinking the last 10. If a different pot falls without making your call, your opponent can take the shot or pass it back.
- **Cutthroat** has three fixed groups in seat order, 1–5, 6–10 and 11–15. Protect yours. Pot an opponent’s ball to continue. A scratch restores one sunk ball per opponent where possible, so an eliminated player can come back. Last group on the table wins.
- **Last Cue Standing** is for 2–8 players. Start with three lives and take one shot per turn. Lose one for a miss or timeout, two for a scratch. Sink a ball cleanly to keep all remaining lives. When the table clears, the balls refill. Last player with a life wins.
- **Table conditions** apply to every player. Use Slow, Standard or Fast cloth and Casual, Standard or Tournament pockets. Tighter pockets leave less room for error.
- **Retry shot** restores the starting position and aim in free practice. Use **Edit layout** to place the selected ball by clicking the cloth. Pick **Finish layout** to shoot. **Saved drills** keeps five local setups including cloth and pocket settings.
- **Replay** shows the last recorded shot. A replay never rewinds an online game or pauses its clock. Use **Statistics** for scoring percentage, pots, scratches, banks and streaks for this rack. A bank counts when the potted ball hit a cushion before dropping on a scoring shot.
- **Break order** lets regular matches alternate, pick a fixed breaker, or randomize each rack. For doubles the choice is by team. Tournament matches always randomize the breaker.
- **Private tables** takes the table code and access token from your host. **Connection settings** only sets the relay address. A blank address uses the default relay.
- **Winner stays** is optional for public singles. Spectators use **Challenge Winner** to queue for the losing seat, or **Leave Table** to return to the lobby and drop out of the queue. **Session scores** tracks each player's wins and losses across seat changes.
- **Tournaments** offers four-, eight-, or sixteen-player singles events with single or double elimination. Registration closes automatically when full. Matches can run on separate tables at the same time. Reopen the bracket to follow results, spectate, or take your next assigned seat. Each bracket match is one rack.
- **60-second shot clock** starts when the required seats connect in a timed online room. It pauses while balls roll and includes placement time. Timeout passes the turn without granting new ball in hand. In 8-, 9- and 10-ball, three missed clocks in a row on your own turns lose the rack. An accepted shot resets your own streak.
- **Shot guides** apply to all seats if enabled when starting the match. They show the first part of a shot, not a guarantee of later rebounds or a pot.

## Choose your appearances

**Appearances → Dice & Felt** selects one personal dice finish and felt color for Five Dice, Guild & Gild, The Final Final Fantasy, The Bright Trial, and Wyrms & Waygates. Use Test Roll to preview the same animated dice used in games. Existing choices are preserved when updating.

**Appearances → Cues** saves your cue. Options include Maple, Ebony, Rosewood, Azure, Emerald Brass, Violet Pearl, Ember Copper, Ice Silver, Midnight Gold, Cherry Ivory, Jade Lacquer, and Prism. Other players see your cue while you aim. Cue designs don't change the shot.

**Appearances → Tables** changes your own practice cabinet. A match table's style is selected before the local rack begins or when the online room is created. Graphite, Tournament Blue, Walnut, Art Deco, Heritage, and Carbon feature different trim treatments but share the same cloth dimensions, pocket geometry, and gameplay.

General **Settings** contains practice shot guides, dart flick sensitivity, and the relay connection. The enlarged **Help** control opens the game and appearance guide.

## Credits

Thank you to **tailuge**, author of [billiards](https://github.com/tailuge/billiards), the upstream TypeScript billiards project used as Poolshark’s physics reference and porting source. Poolshark adapts the cue strike and elevation, ball motion on cloth, ball-to-ball collision throw, and cushion rebound calculations. The original source is also used for selected parity-test fixtures.

The reference revision is [02947354d1fb1510c0f94426ed265167f7fa7922](https://github.com/tailuge/billiards/tree/02947354d1fb1510c0f94426ed265167f7fa7922). See **NOTICE** for file-level attribution and **LICENSE** for the GPL-3.0 terms. The native Dalamud interface, room relay, and repository icon are Poolshark work.


## Bowling preview

Select **Bowling** from the main tabs. Drag the ball sideways on the approach to choose a release
board and click near the arrows to aim. Adjust **Hook**, choose **Start power
meter**, click **Lock power**, then click **Time release** inside the green zone. The scorecard updates when
the pins settle. **Two players (local)** alternates frames between players on
the same client. Bowling is not yet in the public lobby or tournaments.

### Arcade computer opponents

In **Darts → Local 501** or **Bowling**, pick a Beginner, Intermediate, or
Advanced computer opponent from the **Opponent** menu. Changing the opponent
starts a new game. Computer matches are local only.


### Online bowling

Create a Bowling room from **Public Lobby**. Singles supports two, three, or
four players. Team rooms support 2v2 and 4v4. Each player bowls a full frame
before the next seat, and team scoring adds the individual ten-frame scores.
Spectators see the same roll and scorecard. Bowling tournament brackets use
head-to-head singles matches. A tie in a tournament is replayed.

## Texas Hold'em

The **Hold'em** tab offers local play with up to nine computer opponents.
For online play, create a **Hold'em** room from **Public Lobby** with 2–10 seats.
New players enter at the next deal. **Leave seat** switches to watching and
does not stop the current hand. Online uses play chips and fixed 10/20 blinds.

### Hold'em tournaments and online bots

Tournament Hold'em is a freezeout for up to 50 entrants. No chip refills.
Tables consolidate between hands, and spectators at closed tables follow
the players. Casual public rooms can have optional mixed-skill CPU seats.
Click a CPU seat while watching to take it on the next hand.

## Board Games

Open **Board Games**, choose a game, and
choose local play or create a public room. Five Dice offers solo practice
and public rooms for two through six. Crossword Tiles supports two through
four, including local pass-and-play. Public rooms start when all seats
connect. Spectators see the public board and scores. Concede drops you
from the turn order, and play continues while two or more players remain.
If you have a pending turn for one minute, a dismissible reminder appears.

Five Dice allows three rolls per turn. Click dice to keep them and choose
an unused score category to end the turn. Crossword Tiles uses the ENABLE
English word list and its own 13×13 bonus layout. Select a rack tile, then
a square. Specify a letter when playing a blank. You can also exchange
selected tiles while at least seven tiles remain in the bag, or pass.

**The Final Final Fantasy** is a deduction game for three through six players. Roll to travel, enter a location to make an inquiry, and track your clues in the private notebook.

**Guild & Gild** supports two to eight players. Roll two dice and select a route. Guild Gate pays 200 gold when landed on or passed. Buy deeds or auction them, complete districts to build evenly, and pledge unbuilt properties if you need gold. Click another player's property to make a private offer. After three consecutive doubles or a Fae encounter, wait three turns, pay 500 gold, or use Escape the Fae.

**Gems** supports two through six players, with local pass-and-play
and online rooms. Match color or rank to empty your hand. The four colors are Ruby, Amber, Jade, and Indigo. Special cards
skip or reverse play, make the next player draw cards, or change the active
color. Draw penalties do not stack. Burst (+4) can be played regardless of the active color. Call last card before playing down to one card.
Spectators see hand counts, the discard and active color. Hands are private.

For any board game, choose a CPU difficulty and **Play against computer**.
The Seats control sets the total seats. All seats except yours are CPU
players in that local mode.

## Skyline Express and The Bright Trial

Skyline Express supports two to five captains. Draw fleet cards twice (a face-up Wild uses the whole turn), claim airways with matching color cards or choose one color for neutral airways, or take a voyage contract. Wilds substitute for any fleet color. Open airways use thin segmented fleet-card colors. Claimed airways use a thick continuous captain color with a numbered owner marker matching the captain list. Hover on an airway to see its owner. Cards and contracts are private. When a captain has two or fewer airships left, each captain gets a final turn. Completed contracts score their listed value and incomplete contracts lose that value. Two- and three-player games close both parallel corridors when one is claimed.

The Bright Trial supports two to six players. Roll the animated movement die in the tray. Once it settles, choose a highlighted destination exactly that many spaces away. Regular spaces ask a category question and crossroads offer a choice of category. Every correct answer earns that category's seal if it has not already been collected. Collect all six, navigate to the Grand Trial in the center, and answer correctly to win. A wrong final answer returns you to a spoke. The computer opponents have three difficulty levels.

Both games support local pass-and-play, computer opponents, public rooms, spectators, concession, and rematches. Use the matching client and relay version.




## New classic board games (0.20.0)

- Airship Command: arrange your five vessels, ready your fleet, and select opposing grid coordinates to fire. The opponent's intact fleet is private.
- Crowns of Eorzea: chess with fantasy character pieces, legal moves, castling, en passant, promotion, checkmate and draws.
- Crystal Kings: American checkers. Capture when possible, continue captures with the same piece, and end the turn on crowning.
- Aether Four: drop a crystal into a column and connect four horizontally, vertically, or diagonally.
- The Phantom of Ul'dah: one hidden fugitive and a group of investigators. Use travel tickets, scheduled sightings, and deduction to find the Phantom before the 24th move.
- Wyrms & Waygates: choose a fantasy figurine, roll the die, and follow the enchanted path. Waygates advance you and wyrms send you backward. Reach 100 exactly.

All six support CPU opponents, public rooms, spectators, concessions and rematches. Wyrms uses the shared animated dice tray.

## 0.21.0 board game updates

**Wyrms & Waygates — Adventure mode.** Roll 3 or 6 to draw one card from the shuffled 30-card deck after normal movement. Resolve every card immediately; if prompted, select an active opponent before the turn can end. Cards move players forward or backward, use the next waygate or previous wyrm, swap positions, or grant Bravery. A Potion of Bravery is discarded immediately and leaves a gold protection glow on the figurine until it prevents the next wyrm slide. Protection does not stack. Used cards are reshuffled when the deck empties. The exact-roll finish still applies, and reaching space 100 ends the game immediately. All movement, card choices, and protection are synchronized with the relay. Matching portal letters and colors identify their entrances and exits. Wyrm trails indicate the direction and landing space.

**Guild & Gild.** Choose one of the fantasy figurines before your first roll. The themed city map, colored district bands, ownership outlines, merchant standings, and larger roll control use the existing game routes and rules.

**The Final Final Fantasy (0.21.1).** The investigation board has nine illustrated locations, high-contrast road squares and movement distances, brass entrance markers, matching Skyferry A/B labels, character tokens, and a larger roll control. The exact original movement graph and room spacing are preserved.


**Animated dice appearances (0.21.3).** Appearances includes twenty dice finishes, ten tray finishes, Playful Bounce, Chasing Pips, Happy Six, Arcane Shimmer, and Aether Pulse. Effects are optional and can be mixed independently. Random per die chooses an eligible pip or texture animation independently for every die. Constellation connects glowing pips, Magnetic Pips attract and repel, Fireflies flutter and glow, Domino Wave pulses pips in sequence, Elemental Magic adds fire, frost, lightning or aether, and Critical Celebration fires celebratory sparks on maximum rolls. The fixed result remains visible during pip movement and all pips return to their standard positions. Appearance choices are cosmetic and saved locally. Test Roll and Test Six use the same renderer and rolling motion.

**Shared dice appearances (0.21.6).** Each accepted board-game roll carries the selected skin, pip animation and texture animation of the roller. Opponents and spectators see the same choices, including Random per die, and keep their own tray felt preference.

**Holdem play timer warning (0.21.7).** The acting player cards pulse red in the final ten seconds of a timed online turn. The warning clears when the turn advances or the hand ends.

**Holdem alarm (0.21.8).** In Settings, enable Holdem turn alarm to hear a short alert at ten and five seconds remaining on your online turn. Test alarm previews the sound.

**Dice roll sounds (0.21.9).** In Settings, enable Single die roll and Multiple dice roll independently. The appropriate sound plays when visible dice begin rolling, including opponent, computer and spectator views. Five Dice uses the single sound when only one die is rerolled. Preview buttons play each sound.

**Holdem card sounds (0.21.9).** Enable Poker card shuffle and Poker card deal separately in Settings, with individual Preview buttons. New hands play the selected shuffle and deal sounds. The deal option also covers the flop, turn and river.

**Holdem timer (0.21.10).** Online human players have 45 seconds to act on each turn. Cards flash at 10 seconds remaining; the optional timer alarm sounds at 10 and 5 seconds.

## Cards Against Eorzea

A judge-and-answer party game for three to ten players, with local computer opponents, public rooms and spectators. Select any combination of the original and community packs. The community packs contain adult humor. Each non-judge chooses the number of response cards printed on the prompt, then submits them in the chosen order. The judge sees anonymous entries and awards one point to a favorite. After the reveal, the judge starts the next round and judging rotates. First to the configured score wins. The optional round timer resolves missed actions automatically. Hands are private; spectators see the prompt and anonymous entries, and identities after judging. Poker shuffle and deal sound settings also apply to this game. Community deck credits and licenses are included in licenses/Quips-ATTRIBUTION.md.

## Crystal Dominion

A fantasy territory game for 2–4 players. Two players begin with four pre-positioned pieces, then each places two more; three or four players place two pieces each. The opening follows a snake order. On a turn, select one piece, move it zero, one or two orthogonal steps (never through pieces or walls), then build one wall on an interior edge adjacent to its final square. In three- and four-player games, each player can instead break an adjacent wall once per match. Confirm the combined move. Each square in a wall-separated region containing only your pieces is worth one point. Empty and contested regions are neutral. The game ends when all pieces are in exclusive territories or no turns remain. The largest single region breaks a score tie. The turn timer is 90 seconds, with a random legal action on expiry. Computer opponents, spectators, concessions and rematches are supported.

The Bright Trial has 3,249 questions across six categories, including science, geography, arts and entertainment, history, words and literature, and sports and games. Answer positions are shuffled every time. A category is drawn without repetition until exhausted; room rematches and local practice retain question history. Community credits are in licenses/BrightTrial-ATTRIBUTION.md.

## Reconnecting to online games

Poolshark automatically retries an interrupted connection using the same table ticket. The connection status and Reconnect button appear above every game. If you rejoin as a spectator while your original player seat is reserved, use Reconnect Player to return to your original seat. In board games the owner can confirm Restore seat for an away player whose matching display name is connected as a spectator; this transfers that spectator to the original seat without changing the game state. It invalidates the abandoned ticket. Player tickets are retained for the current plugin session.

The Bright Trial allows 20 seconds to answer once a question appears, including the Grand Trial. The countdown pauses while an online game waits for disconnected players. Expiration reveals the answer, awards no seal, and advances to the next player.

### Public board game waiting rooms
Create a room with a maximum player count. Players may join, take open seats, or stand up while waiting. The host chooses Start Game once the minimum number of connected players is seated. The game uses that actual group. New arrivals can watch until the game ends. Existing players can reconnect to their seats. After the game, ready up for a rematch, or the host can Open lobby again to allow a different group and start another game in the same room.

## Hearts and Spades (0.30.1)

Choose Card Games, then Hearts or Spades. Host a public room for four players, play with three computers, or pass the screen between four local players. In Spades, sit in positions 1 and 3 or 2 and 4 to play together. Your partner cannot see your cards. Spectators can review completed tricks. Conceding ends the game. In Spades the other partnership wins. In Hearts the lowest remaining score wins.

**Hearts.** Pass three cards left, right, across, then keep your hand on the fourth deal. Start with the two of clubs and follow suit when possible. Avoid points on the first trick unless forced. Hearts cannot lead until broken unless you hold only hearts. Each heart costs one point and the queen of spades costs 13. Take all 26 to give everyone else 26 instead. The host can instead subtract 26 from the shooter or enable the jack of diamonds for a separate ten-point deduction. Lowest score wins when anyone reaches 100 or 50 in a short match.

**Spades.** Bid individually and combine bids with your partner. Follow suit if possible. Spades beat other suits and cannot lead until broken unless forced. Make the contract for ten times the bid plus one per extra trick, or lose ten times the bid. Each ten extra tricks cost 100 points. Nil earns 100 for taking no tricks or loses 100 otherwise. Failed nil tricks do not count toward the contract. Hosts can disable nil or bag penalties. Reach 500 or 250 in a short match with a lead to win.

## Bowling 0.33.0

Choose Bowling for solo, pass-and-play or a computer match. Set the mode and oil pattern before bowling. Changing the mode, opponent or oil starts a new local match. For an online game use Create public table, Bowling. Baker doubles requires 2v2. Elimination uses singles. Drills are local. Head-to-head tournaments support the two-seat formats.

Drag near the foul line to set your starting board. Click the arrows to aim. Hook controls direction and Spin adjusts strength. Start the meter, lock your power and stop the marker inside the green zone. The local preview assumes 80 percent power until you start the meter. The ghost shows the previous throw. Impact replay shows the deck in slow motion. Both online players and spectators need 0.33.0.

Under Appearances > Bowling choose the ball construction, finish, lane and release hand. Left-handed delivery mirrors hook direction. Plastic travels straighter, urethane turns gently, reactive is balanced and pearl breaks later. Heavy and lightweight change speed and momentum. Enable bowling effects under Settings > Sound. Public lane style and oil are set by the host. Short oil grips earlier, long oil later and sport has less help at the edges. Repeated traffic increases grip. Drills hold the oil constant.

Cosmic uses standard scoring with neon lighting. No-tap awards a strike for nine pins on the first ball of a fresh rack. Baker teammates alternate entire frames on one shared scorecard, including tenth-frame fill balls. Spare Challenge awards ten per cleared leave. Precision awards ten per gold pin and deducts two per other pin. Elimination drops the lowest single bowler each round, keeps tied low bowlers, then uses surviving totals after ten rounds. Drills repeat your chosen pin arrangement.

## Euchre (0.34.0)

Under Cards, choose Euchre. Seats 1 and 3 face 2 and 4. First team to 10 wins, or 5 in a short match.

Each player receives five cards from a deck of nines through aces. Starting left of the dealer, order up the face-up suit or pass. If ordered up, the dealer takes that card and privately discards one. If everyone passes, choose a different suit or pass. Eight passes rotate the dealer and start a fresh deal. Stick the dealer forces the final player to choose.

Call alone during either round to sit your partner out. The first active player left of the dealer leads. Follow the suit led if able. The jack of trump beats the same-color jack, then ace, king, queen, ten, nine. Both jacks belong to trump. Highest trump wins, otherwise highest card of the suit led wins. The winner leads next.

The calling team earns one point for three or four tricks, two for all five, or four for all five alone. With fewer than three tricks the defenders earn two.