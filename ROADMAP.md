# Roadmap and phase status

Last updated 2026-12-03. Status values: **Done (tested)**, **Partial**, **Blocked**, **Not started**.
"Done" means the code exists *and* its automated tests pass here; nothing below has run on a device.

| # | Phase | Status | What exists | What is missing / blocked |
|---|---|---|---|---|
| 1 | Repository inspection & technical design | **Done** | Empty repo inspected; toolchain probed; architecture, networking and backend decisions documented | Vendor docs (Photon/Unity) unreachable from the build environment: re-verify the networking comparison |
| 2 | Unity project setup & architecture | **Partial** | Layered architecture; engine-agnostic core UPM package; client package skeleton (config assets); localisation table | **Blocked:** no Unity Editor/licence in the environment (Unity download hosts blocked). Unity project not created; client code not compiled |
| 3 | Movement, camera, physics, controls | **Partial** | `MovementModel` (run/jump/dive/coyote), validated tuning, input protocol & sanitizer | Unity character motor, camera, touch controls (needs Editor) |
| 4 | School map & obstacles | **Partial** | Greybox gameplay volumes for three wings, floor gaps, tile arena, broom hazard (rules side) | 3D level, art, obstacle prefabs, layout baker from scene markers |
| 5 | Three production game modes | **Partial** | Rules for Escape the Classroom, Teacher Is Coming, Crazy Obstacle Race: complete and tested headless | Presentation, HUD, audio, tuning with humans |
| 5b | Browser play-test demo | **Done (tested in headless Chromium)** | `demo/web`: three modes vs 11 bots, keyboard + touch, results/podium | Prototype only; rules are a hand port of the C# core and must be kept in sync manually |
| 6 | Bots & local testing | **Done (tested)** for rules | Bot brains, bot fill, autopilot, headless 12-player runner, 40-match soak | Bots driving the real Unity motor (raycast ground probe), practice mode UI |
| 7 | Multiplayer sessions, rooms, matchmaking, reconnect | **Partial** | Roster/reconnect/abandon logic (tested); backend rooms, matchmaker hook, assignments, tickets (unit tested; integration written) | Netcode spike + integration (Fusion 2 proposed); game-server host; fleet allocator; integration tests not yet run |
| 8 | Backend accounts, profiles, progression, inventory, leaderboards | **Partial** | Nakama runtime with all MVP RPCs; atomic purchases; signed results; leaderboards | Google/Apple sign-in linking; integration run; deployment |
| 9 | UI, sound, animation, onboarding | **Not started** | Screen list and flows in GAME_DESIGN.md; EN/HI strings | Everything Unity-side |
| 10 | Security, moderation, anti-cheat, privacy | **Partial** | See SECURITY.md table (most controls implemented & tested) | Independent review, key rotation, edge rate limiting, legal review |
| 11 | Automated tests, performance, device testing | **Partial** | 55 core + 12 backend unit tests; CI workflow | Unity tests, device profiling, network emulation tests |
| 12 | Android release, iOS prep, deployment | **Not started** | Build settings, checklist, CI outline in BUILD_AND_RELEASE.md | Everything requiring Unity, devices, store accounts, servers |

## Next steps, in order

1. **Unblock Unity:** run this repo where the Unity CLI can install Unity 6 LTS (your machine or a cloud
   environment that allows Unity's download hosts), accept the licence, create `game/unity`, add packages.
2. **Vertical slice (local, offline):** character motor using `MovementModel`, follow camera, touch controls,
   greybox classroom course, Escape the Classroom vs bots driven by `MatchSession` in-process.
3. **Networking spike** (2 weeks): confirm Fusion 2 vs NGO against the exit criteria in NETWORKING.md.
4. Run backend integration tests in CI; add Google/Apple linking; deploy staging.
5. UI Toolkit screens, onboarding, tutorial; then art/audio pass; then device performance work.

## Recommended timeline (solo developer + Claude Code; estimates, not commitments)

Core playable prototype 2 weeks · map and 3 modes 3 weeks · multiplayer 3–5 weeks · backend and accounts
2 weeks · UI, characters, animation 2–3 weeks · testing and optimisation 2–3 weeks · closed beta 2 weeks.
Launch small: aim for 100 beta testers and 30 who return voluntarily before expanding content.

## Post-MVP backlog

Canteen Rush and Brain Battle modes · daily/weekly challenges and achievements (no streak punishment) ·
seasonal earnable cosmetics · party system across matches · friend invites via deep links · spectate after
elimination · more regions · moderation dashboard.
