# Poolshark 0.7.3

The person who creates a public room can use /pool end, /poolshark end, or End Table in the window header. Confirm End Table to close it, discard the rack, remove it from the lobby and disconnect seats and spectators. Cancellation keeps the room. The original creator ticket authorizes closure. A replacement taking Player 1, the opponent, and spectators do not inherit it. If the creator no longer has the ticket or an administrator revoked it, use Manage-Poolshark-Tables.ps1.

Deploy the matching relay and publish the client using Distribute-Poolshark.ps1 from the distribution bundle between games. It keeps poolshark.v4. No new admin secret is needed. The Cloudflare rollout can leave an old container running until it becomes idle; create a fresh room after the new image starts. The published installer will continue to use the same existing Dalamud repository URL.

The API 15 build, owner authorization, in-process relay, and Worker routing tests passed. This update has not been deployed or verified inside FFXIV by this session.

