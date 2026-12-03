# Last Bench Legends

A colourful 3D multiplayer party game set in an original school. 8–12 players race, sneak and survive
through short rounds: **Escape the Classroom**, **Teacher Is Coming!** and **Crazy Obstacle Race**. Mobile
first (Android, then iOS), Unity 6 LTS + C#, server-authoritative multiplayer, Nakama backend, cosmetic-only
monetisation.

## Status (honest summary)

This is an early, phase-based build. **There is no playable Unity build yet**: the environment this was
built in could not install the Unity Editor (Unity's hosts were blocked, and no licence was available).
What exists and is verified:

- `game/com.lastbench.core`: the complete server-authoritative gameplay rules as an engine-agnostic Unity
  package: match flow, the three modes, bots, reconnect handling, input sanitising, movement model,
  anti-cheat validation, signed join tickets and results. **55 automated tests pass** (.NET 8).
- `backend/nakama`: Nakama 3.42 TypeScript runtime for profiles, XP, coins, cosmetics, rooms, matchmaking
  assignments, signed result ingestion, leaderboards, reports/blocks and privacy controls. Type-checked;
  **12 unit tests pass**; 14 live integration tests are written but **not yet run**.
- CI workflow, environment configs (dev/staging/production), EN + HI string table, full design docs.

See [ROADMAP.md](ROADMAP.md) for per-phase status and what is blocked.

**Playable browser demo:** `demo/web/index.html` is a single-page three.js prototype of all three modes
against 11 bots (keyboard and touch). It is a JavaScript port of the core rules for quick play-testing and
sharing, not the Unity game: no online play, accounts or final art. Open it from a local web server, or use
the published preview link.

## Repository map

| Path | What |
|---|---|
| `game/com.lastbench.core/` | Gameplay core (UPM package, no UnityEngine dependency) |
| `game/dotnet/` | .NET solution that compiles and tests the core outside Unity |
| `game/com.lastbench.client/` | Unity-side package (early skeleton, not yet compiled) |
| `game/localization/` | UI string table (English, Hindi) |
| `backend/nakama/` | Backend runtime, configs, docker compose, tests |
| `.github/workflows/ci.yml` | CI: format, build, tests |

## Quick start

```bash
dotnet test game/dotnet/LastBench.sln
```
```bash
cd backend/nakama && npm ci && npm test
```
Backend stack and integration tests: see [BACKEND.md](BACKEND.md#run-locally).

## Documentation

[ARCHITECTURE](ARCHITECTURE.md) · [GAME_DESIGN](GAME_DESIGN.md) · [NETWORKING](NETWORKING.md) ·
[BACKEND](BACKEND.md) · [SECURITY](SECURITY.md) · [TESTING](TESTING.md) ·
[BUILD_AND_RELEASE](BUILD_AND_RELEASE.md) · [ROADMAP](ROADMAP.md)

## Principles

Never trust the client · one rules implementation for client, server and tests · providers behind
interfaces · no loot boxes, no pay-to-win, no pressure tactics · safe defaults for a young audience
(no free-text chat, analytics opt-in for adults only) · original art, characters and audio only.
