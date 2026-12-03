# Testing

## Run

```bash
dotnet test game/dotnet/LastBench.sln
```
```bash
dotnet format game/dotnet/LastBench.sln --verify-no-changes
```
```bash
cd backend/nakama && npm ci && npm test
```
Integration (needs Docker; see BACKEND.md for the `.env` setup):
```bash
cd backend/nakama && docker compose up -d --wait && set -a && . ./.env && set +a && npm run test:integration
```

## Current results (recorded 2026-12-03, .NET 8.0.134, Node 22)

| Suite | Count | Result |
|---|---|---|
| Core xUnit (`game/dotnet/LastBench.Core.Tests`) | 55 | **55 passed** |
| `dotnet format --verify-no-changes` | — | **clean** |
| Core build with warnings as errors (netstandard2.1, C# 9) | — | **succeeded** |
| Backend `tsc` strict typecheck against `nakama-common v1.49.0` | — | **succeeded** |
| Backend unit (`test/unit.test.mjs`, runs the built `build/index.js`) | 12 | **12 passed** |
| Backend live integration (`test/integration.test.mjs`) | 14 | **not run**: starting a local Postgres + Nakama was not permitted in the build environment; runs in CI |
| Unity EditMode/PlayMode tests | 0 | **none yet**: no Unity Editor available |
| Device tests | 0 | **none yet** |

## What the core tests cover

- **Determinism:** RNG sequence pinned and cross-checked against an independent Python implementation;
  same seed → byte-identical match result; different seed → different result.
- **Config validation:** defaults valid; invalid values reported; map layouts valid for 12 players.
- **Input:** quantization never exceeds the unit circle; NaN safe; replay/out-of-order rejection; forged
  button bits stripped; `sbyte.MinValue` clamped; emote rate limit.
- **Movement:** speed cap, single jump per press, no air jump, dive cooldown, gap clearance vs map gaps.
- **Modes:** checkpoint order enforced (teleport-to-finish fails), respawn at last checkpoint, NaN position
  handled; teacher phases always warn before watching, grace window respected, hidden players safe, pages
  required, seeded schedule reproducible; tiles always warned before dropping, arena never fully disappears,
  elimination-order placements with shared first place, broom hits grounded players only.
- **Full matches:** 12-player bot matches through all three modes (3 seeds + a 40-seed soak); bots
  competent enough to finish; zero anti-cheat false positives.
- **Reconnect:** autopilot while disconnected, reconnect within grace, abandonment after grace, early end
  when all humans leave; roster full/duplicate/late-join rules.
- **Anti-cheat:** teleport reverted and struck; maximal forged input cannot exceed run speed; replayed
  packets ignored.
- **Tokens:** join ticket round trip, expiry, wrong match, wrong key, tampering, malformed input, and a
  **shared C#/TypeScript test vector** (independently computed with Python `hmac`); result signature
  covers canonical JSON; canonical JSON escaping.

## Bugs found by testing during development

1. Stick quantization by rounding produced vectors slightly longer than 1 → now truncates toward zero.
2. Bots kept the previous round's target and ran off the arena at the start of the survival round →
   `BotBrain.ResetForNewRound` (found by a balance probe, now guarded by the soak test).
3. Survival rounds never eliminated anyone (instant bot reactions, arena floor never shrank below one tile
   per player) → bot reaction delay on target changes, arena shrinks to a minimum of 12 % of tiles, and the
   broom hazard was added.

## Planned

- Unity EditMode tests for adapters and ScriptableObject validation; PlayMode tests running the headless
  match through the real character motor; scene smoke test that loads every scene.
- Multiplayer spike tests: 12 clients with network emulation (latency/jitter/loss), reconnect under loss.
- Performance: Unity Profiler + Memory Profiler captures on a low and a mid-range Android device per
  release; frame-time and memory budgets in ARCHITECTURE.md as pass/fail gates.
- RPC fuzzing for the backend; load test of matchmaker and result ingestion.
