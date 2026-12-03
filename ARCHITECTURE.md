# Architecture

Status legend used across the docs: **Done (tested)** = code exists and automated tests pass in this repo ·
**Written, not run** = code exists but has not been executed · **Planned** = designed, no code yet.

## Principles

1. **Server authority for everything that matters.** Clients send only quantized input
   (`PlayerInput`: stick + buttons + sequence). The game server owns movement, match state, scoring and
   eliminations; the backend owns XP, coins, inventory and leaderboards. No client-submitted score,
   currency or inventory is ever trusted.
2. **One rules implementation.** Gameplay rules live in an engine-agnostic C# package
   (`com.lastbench.core`, `noEngineReferences: true`) that runs unchanged in the Unity client (prediction and
   presentation), the Unity dedicated server (authority) and the .NET test suite (CI).
3. **Replaceable providers.** Gameplay and UI code talk to `IBackendService`, `IMatchTransport` and
   `IAnalytics` (`Runtime/Services/BackendContracts.cs`). The networking SDK and backend are adapters.
4. **Deterministic where it pays.** Seeded RNG (`DeterministicRandom`, SplitMix64 + xorshift64*), integer
   ticks and seeded schedules make teacher timings, tile drops and bots reproducible for replays, tests and
   balancing. Physics itself (PhysX) is not deterministic and is not required to be: the server is authoritative.

## System overview

```
 ┌──────────────── Android / iOS client (Unity 6) ────────────────┐
 │ UI (UI Toolkit) · Input · Camera · Presentation · Audio         │
 │ com.lastbench.client  ── adapters ──▶ IBackendService (Nakama)  │
 │        │                             IMatchTransport (netcode)  │
 │        ▼                                                        │
 │ com.lastbench.core (prediction: MovementModel, mode state view) │
 └───────┬─────────────────────────────────────┬──────────────────┘
         │ HTTPS/WSS: auth, profile, shop,       │ UDP: inputs ▶ / ◀ snapshots + ModeEvents
         │ rooms, matchmaker, reconnect          │ (join ticket verified on connect)
         ▼                                       ▼
 ┌──────── Nakama 3.42 (backend) ────────┐   ┌──── Unity dedicated server (headless) ────┐
 │ TS runtime: profiles, economy, shop,  │   │ MatchSession + mode rules + bots           │
 │ rooms, matchmaker hook, tickets,      │◀──│ InputSanitizer, MovementValidator,         │
 │ signed result ingestion, moderation,  │S2S│ AntiCheatLedger                            │
 │ analytics (consent-gated)             │   │ Posts HMAC-signed MatchResult (http_key)    │
 │ Postgres                              │   └────────────────────────────────────────────┘
 └───────────────────────────────────────┘         ▲ allocated per match by the fleet allocator
```

## Repository layout

| Path | Contents | Status |
|---|---|---|
| `game/com.lastbench.core/` | UPM package: rules, modes, bots, match flow, validation, tickets, service contracts, headless simulator | Done (tested) |
| `game/dotnet/` | .NET 8 solution compiling the core package sources (netstandard2.1, C# 9 = Unity 6 language level) + 55 xUnit tests | Done (tested) |
| `game/com.lastbench.client/` | Unity-side package (only config ScriptableObjects so far) | Written, not compiled |
| `game/localization/ui_strings.csv` | English + Hindi string table, ready for Unity Localization import | Done (Hindi needs native review) |
| `backend/nakama/` | Nakama TypeScript runtime, configs per environment, docker compose, tests | Unit tests done; integration written, not run |
| `.github/workflows/ci.yml` | Format, build and test for core and backend; backend integration via docker compose | Written, not run on GitHub yet |

The Unity project itself (`game/unity/`, created with the Unity CLI) does not exist yet: no Unity Editor or
license is available in the environment this was built in. See ROADMAP.md, Phase 2.

## Core package modules (`game/com.lastbench.core/Runtime`)

| Folder | Responsibility |
|---|---|
| `Determinism/` | `DeterministicRandom`, `TickClock` (30 Hz default) |
| `Geometry/` | `Vec3`, `Aabb` (engine-agnostic; adapters convert to `UnityEngine.Vector3`) |
| `Config/` | `MatchConfig`, `MovementConfig`, per-mode configs, all with `Validate()` |
| `Input/` | `PlayerInput` (sbyte stick, button flags, sequence), `InputSanitizer` |
| `Movement/` | `MovementModel`: run, jump (coyote time, no air jumps), dive with cooldown/recovery, gravity |
| `Match/` | `Roster` (8–12 seats, bot fill, reconnect grace), `MatchSession` (state machine), `MatchResult` (canonical JSON) |
| `Modes/` | `EscapeTheClassroomRules`, `TeacherIsComingRules`, `CrazyObstacleRaceRules`, `LevelLayout`, factory |
| `Bots/` | `BotBrain` + `BotProfile` (easy/normal/hard): emits the same `PlayerInput` humans send |
| `Validation/` | `MovementValidator`, `AntiCheatLedger` |
| `Security/` | `JoinTicketCodec`, `MatchResultSigner` (HMAC-SHA256, constant-time compare) |
| `Services/` | `IBackendService`, `IMatchTransport`, `IAnalytics`, DTOs, analytics event allowlist |
| `Simulation/` | `HeadlessMatchRunner`, `HeadlessWorld`, `SchoolMapLayouts` (greybox volumes of the MVP map) |

## Key flows

**Quick match.** Client opens a Nakama socket and adds a matchmaker ticket → server hook
`beforeMatchmakerAdd` clamps it (2–12 players, no custom query) → on match, `matchmakerMatched` allocates a
game server, stores a server-only assignment per player and notifies each with address + join ticket
(HMAC, 120 s) → client connects to the game server, which verifies the ticket (`JoinTicketCodec.Verify`) and
adds the player to the `Roster` → server fills empty seats with bots and starts.

**Population fallback.** Matchmaker widens after ~20 s (`max_intervals`); a lone player can also call
`match_practice` (solo + bots). Bots use the same input path as humans.

**Reconnect.** On disconnect the roster keeps the seat for `ReconnectGraceSeconds` (45 s) and a bot
autopilots the character. The client calls `match_active`, gets a fresh ticket, reconnects and the roster
returns `Reconnected`. After the grace window the player is `Abandoned` (listed in results, no rewards).
If every human abandons, the match ends early to free the server.

**Results and rewards.** Server serializes `MatchResult.ToCanonicalJson()`, signs it with
`MATCH_RESULT_KEY` and calls `match_result_submit` with the Nakama `http_key` (server-to-server). The backend
verifies the signature, re-derives points from placements, accepts each match once (create-only write),
rewards only players it assigned to that match, applies the daily coin cap and writes profile + wallet
atomically (`multiUpdate`), then the weekly leaderboard.

## Client architecture (planned, Phase 2–3)

- **Composition root** `Bootstrap` scene: loads `EnvironmentConfigAsset`, constructs services
  (`NakamaBackendService`, transport adapter, analytics), then loads the main menu via Addressables.
- **Scenes:** `Bootstrap` → `MainMenu` (lobby, shop, profile, settings) → `School_Map` (additive wings per
  mode, loaded asynchronously) → results overlay.
- **UI:** UI Toolkit for menus/HUD (one runtime panel, USS theme tokens), safe-area aware.
- **Presentation** subscribes to replicated `ModeEvent`s (checkpoint, caught, tile warned/dropped, sweeper hit)
  to drive VFX/SFX; no gameplay decisions on the client.
- **Pooling** for VFX, audio voices, tile debris, name tags; no per-frame allocations in gameplay loops.
- **Addressables** groups: `core` (in build), `school_map`, `characters`, `cosmetics` (remote-capable so
  cosmetic drops don't need a store update).

## Performance budgets (targets, to be validated on device in Phase 11)

| Budget | Target (mid-range Android, e.g. 4 GB RAM, Mali-G57 class) |
|---|---|
| Frame rate | 60 fps menus, 60 fps gameplay with 30 fps fallback tier |
| CPU main thread | ≤ 10 ms at 60 fps |
| Draw calls / SetPass | ≤ 150 / ≤ 60 (SRP Batcher, GPU instancing for props) |
| Triangles on screen | ≤ 250k |
| Character | ≤ 6k tris, 1 material (atlas), ≤ 30 bones |
| Memory (PSS) | ≤ 700 MB total, textures ≤ 250 MB (ASTC 6x6) |
| Install size | ≤ 150 MB base APK/AAB |
| Network (client) | ≤ 10 KB/s down, ≤ 2 KB/s up during a match (estimate; measure in spike) |
| Battery | 30 fps cap in menus, no busy-polling sockets, adaptive performance tiers |
