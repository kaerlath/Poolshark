# Poolshark 0.15.0 — Texas Hold'em tester preview

Play-chip no-limit Hold'em with fixed 10/20 blinds and 2,000-chip starting
stacks. Open Hold'em for local play, choose 2–10 seats and one of three bot
levels, and deal a hand. Online, choose Hold'em when creating a public room.
Two eligible connected players are enough to start even at a ten-seat table.

New players can watch immediately and get cards on the next deal. A voluntary
departure folds a non-all-in hand; committed chips stay in the pot. A departing
all-in hand stays in contention. A disconnect reserves the seat for 90 seconds
without stopping the 25-second action timer. The relay deals and scores, and
only the owner of a live hand receives its private cards.

Run a multiway all-in with unequal stacks and watch from a separate account.
Try leaving during a hand, taking the open seat from spectator, and reconnecting
as the same player. Bots are local-only for this preview. No poker tournaments,
real-money chips, or persistent chip balances. The C# engine is independently
implemented, with PokerTH used as a design and rules reference:
https://github.com/pokerth/pokerth

Deploy the matching relay before publishing the client.
