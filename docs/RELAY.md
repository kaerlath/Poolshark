# Cloudflare relay plan

Status: design only. Nothing has been deployed, and no plugin network code is enabled.

## Authority and transport

Use a Worker for session issuance and routing, a hibernating WebSocket Durable Object per table, and a separately sharded short-lived table directory for discovery. A client can open multiple read-only subscriptions to observe different tables. Persist match state to Durable Object SQLite. Derive seat and role from verified session identity, never a role field supplied by the socket. Use expiring scoped join tickets and rotating seat-resume tokens, without FFXIV credentials. Store only the identity data needed to run tables.

A client submits only its intent: shot ID, table revision, engine version, quantized heading, speed and signed tip offsets. Ball placement is a separate validated command. The table checks identity, seat, turn, phase, revision, offsets, ranges, placement, duplicate IDs and payload size before accepting work. Spectators may subscribe but cannot send game commands. Apply connection and message limits per account and table, bound queues and replay windows, and close slow consumers cleanly.

The Durable Object owns the canonical board, outcomes and turns. It must run or invoke the authoritative simulator and rules evaluator. Do not accept shooter-submitted trajectories or results as truth. Start with an integer/fixed-point deterministic kernel compiled to WebAssembly with the same module embedded in both Worker and .NET client, subject to measured Worker CPU budgets and client integration. The existing C# floating-point practice engine is not an authoritative cross-runtime contract. If shared execution is not viable, ship compressed server-generated playback and let clients interpolate. Do not silently promote prediction to authority.

## Ordering, playback and recovery

1. On join send a snapshot containing a monotonic sequence, match and engine version, tick, phase, ball IDs and states, placements, groups, turn and score. Add accepted shot inputs and their start tick for an in-progress shot.
2. Reserve a shot exactly once with a durable pending record keyed by seat and shot ID. Compute from that immutable starting snapshot. Atomically commit outcome, resulting board and ordered events before broadcasting. Recovery of pending work must be idempotent. If simulation fails, resolve the reservation explicitly and leave the canonical board unchanged.
3. Send shot playback metadata and input to both players and spectators. Clients simulate from the canonical shot start, or stream/interpolate server frames when no exact engine is available. Clients can predict visuals but may not progress the game without the authoritative end event. Keep cosmetic aim telemetry distinct and droppable.
4. Send an authoritative final snapshot and digest over versioned, canonical byte serialization. A client with a different digest discards its prediction and converges to the snapshot. Never hash JSON text or architecture-specific floating-point memory.
5. On reconnect send last applied sequence and a seat-resume token if applicable. Replay durable events when the cursor is in retention. Otherwise send a fresh snapshot, including active-shot context. Use serialized WebSocket attachments to restore authenticated role and cursor after Durable Object hibernation. The same snapshot protocol handles late spectators and gap repair.

## Gates before availability

- Port pocket jaws, ordered outcome capture and a named eight-ball rule set. Specify break, group assignment, called shots, foul and eight-ball cases before wiring authoritative turns.
- Validate reference fixture agreement over complete shots, including break, bank, draw, side-spin, pockets and edge cases. Run shared engine across Windows client and Worker runtime with exact canonical end-state comparisons.
- Test duplicated intents, stale revisions, seat impersonation, spectators sending inputs, idempotent reserve/commit recovery, out-of-order/gapped delivery, hibernation, slow clients and reconnect during a shot.
- Set Worker CPU, message size, active-table and spectator targets from a measured mixed workload. Record latency percentiles and failure rates before choosing production limits.
- Run both clients plus a spectator against one table, then mixed roles across multiple tables. Confirm no messages cross table boundaries and reconnection converges without double-applying a shot.

Platform reference: https://developers.cloudflare.com/durable-objects/best-practices/websockets/
