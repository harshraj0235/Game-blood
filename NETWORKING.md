# Networking

## Requirements

- 8–12 players per match on mobile networks (high jitter, 80–250 ms RTT, packet loss, app backgrounding).
- Server-authoritative movement, match state, scoring and eliminations; clients send input only.
- Client-side prediction for the local character so controls feel instant; interpolation for others.
- Physics interaction (bumping, knockback, moving platforms) resolved on the server.
- Dedicated servers (a host-player model lets the host cheat and leaves when the host quits).
- Provider replaceable behind `IMatchTransport`; join authorization via backend-signed tickets.

## Options evaluated

> Caveat: vendor documentation sites (Photon, Unity docs) were blocked by the network policy of the
> environment this was written in. The comparison below is from prior knowledge and must be re-verified
> (current versions, Unity 6 support, pricing) before committing. That verification is the first task of
> the networking spike (ROADMAP.md, Phase 7).

| Option | Authority model | Prediction / lag comp | Fit for a physics party game | Cost / risk |
|---|---|---|---|---|
| **Photon Fusion 2 (Server mode)** | Dedicated server | Built-in tick-based prediction & reconciliation, lag-compensated hits, physics addon | Strong: designed for exactly this; mobile-proven | Commercial licence + CCU pricing; closed source SDK; hosting of server binaries is ours |
| Unity Netcode for GameObjects + dedicated server | Dedicated server | No full built-in input prediction/reconciliation for characters (must build it) | Medium: free and first-party, but prediction is significant custom work | Free; more engineering; Unity transport/relay ecosystem |
| Unity Netcode for Entities | Dedicated server | Full prediction/rollback | Strong technically | Requires DOTS/ECS rewrite of gameplay; steep for a small team |
| Photon Quantum 3 | Deterministic rollback, server plugin validation | Built in (deterministic) | Excellent for this genre | Gameplay must be written in Quantum's ECS/DSL, not our portable core; commercial |
| FishNet | Dedicated server | Prediction v2 available | Medium–strong | Free/open source; community-maintained, support risk |
| Mirror | Dedicated server | No built-in prediction | Weak for physics-heavy play | Free; mature but dated for this use |

## Decision (proposed default, to confirm in the spike)

**Photon Fusion 2 in Server mode**, hosted as a headless Unity Linux build per match, with:
- our `com.lastbench.core` `MatchSession` running inside the Fusion server simulation;
- `MovementModel.ApplyInput` used in Fusion's predicted `FixedUpdateNetwork` on client and server;
- ticket verification in the connection-request callback before a player object is spawned.

**Why:** it gives server authority *and* production-grade prediction with the least custom netcode, which
is the largest risk for a small team. **Trade-offs:** licence/CCU cost, vendor lock-in (contained by
`IMatchTransport` and by keeping rules out of Fusion types), closed source.

**Fallback:** NGO + dedicated server with a custom prediction layer built on `MovementModel` (the core is
already structured for it). Choose this if Fusion pricing or terms do not fit at target scale.

**Spike exit criteria (must pass before full integration):** 12 clients (mix of devices + bots) on a
mid-range Android over a 150 ms / 2 % loss network link; local input-to-motion ≤ 1 frame; reconciliation
corrections invisible in normal play; server tick ≤ 33 ms at 30 Hz with 12 players; client downstream
≤ 10 KB/s; reconnect within grace restores control.

## Protocol (provider-neutral)

- **Tick rate:** 30 Hz simulation (`MatchConfig.TickRate`), snapshots 20–30 Hz depending on device tier.
- **Client → server:** `PlayerInput` (sequence u32, moveX/moveZ sbyte, buttons byte, emote byte) ≈ 8 bytes
  per tick before transport overhead; redundantly resend the last 3 inputs to survive loss.
- **Server → client:** quantized positions/velocities of nearby players, mode state (teacher phase, tile
  states as a bitset, sweeper angle), and `ModeEvent`s (reliable).
- **Server checks every input:** `InputSanitizer` drops replays/out-of-order packets, strips unknown bits,
  clamps the stick to the unit circle, rate-limits emotes. Cooldowns are enforced by `MovementModel`.
- **Join:** client presents the backend join ticket; server verifies HMAC, expiry and match id, and that the
  user id is not already connected.

## Matchmaking, rooms, reconnect

Implemented in the backend (see BACKEND.md): matchmaker with server-side clamping, private rooms (6-char
codes), `match_practice` for solo + bots, `match_active` for reconnect with a fresh ticket. The game server
side (roster seats, autopilot, 45 s grace, abandonment) is implemented and tested in the core.

## Hosting and capacity (assumptions to measure)

- **Allocation:** `allocator.ts` is provider-neutral; `static` mode is for dev/staging. Production needs a
  fleet integration (candidates: Edgegap, Agones on GKE/GKE Autopilot, or Photon's own hosting options if
  available for Fusion server builds). Production config fails closed until this exists.
- **Region:** start with one Indian region (e.g. Mumbai) given the audience; add regions by latency data.
- **Per-match cost model:** `server_cost/hour = matches_concurrent × vCPU_per_match × price_per_vCPU_hour`.
  Assumption to validate in the spike: a 12-player headless match at 30 Hz uses ≤ 0.5 vCPU and ≤ 500 MB RAM,
  i.e. ≥ 2 matches per vCPU. Bandwidth: ≈ 12 × 10 KB/s ≈ 120 KB/s per match downstream (≈ 0.43 GB/hour per
  match). Plug in your provider's prices; no cost figure is claimed until measured.
- **Battery:** no polling; socket keep-alive at Nakama defaults; game transport idle when backgrounded and
  the server autopilots the character until the player returns or the grace window ends.

## Testing status

| Scenario | Where | Status |
|---|---|---|
| 12-player matches through all three modes | `FullMatchTests` (headless, bots) | Done (tested) |
| Disconnect → autopilot → reconnect within grace | `RosterAndReconnectTests` | Done (tested) |
| Grace expiry → abandoned, match ends when no humans remain | `RosterAndReconnectTests` | Done (tested) |
| Replayed / forged input packets, speed hacks, teleport | `AntiCheatTests` | Done (tested) |
| Matchmaker pairs players, same match id + valid tickets | `integration.test.mjs` | Written, not run |
| Real latency/jitter/loss, real devices | Networking spike | Planned |
