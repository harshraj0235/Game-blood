# Build and release

## Prerequisites (not available in the environment this repo was started in)

- Unity Hub / Unity CLI, **Unity 6 LTS** (latest 6000.x LTS patch at the time of setup) with Android Build
  Support (OpenJDK, SDK & NDK) and iOS Build Support modules; a Unity licence (Personal is fine to start).
- Android device(s) for testing: one low-end (3 GB RAM) and one mid-range (4–6 GB) recommended.
- Docker for the backend stack; a Photon account if the Fusion decision is confirmed.

## Create the Unity project (Phase 2, next step)

Using the Unity CLI (`unity` command) from the repo root, following its `projects create` workflow:
1. Create `game/unity` from the URP 3D template with the Android and iOS modules.
2. Add the local packages `file:../../com.lastbench.core` and `file:../../com.lastbench.client` with the
   CLI's package commands (do not hand-edit `manifest.json`).
3. Add: Input System, Cinemachine, Addressables, Localization, Mobile Notifications (later), Nakama Unity
   client SDK (Heroic Labs, from their GitHub/UPM source), and the chosen netcode SDK after the spike.
4. Open once so `.meta` files are generated, verify zero console errors, commit.

## Android build settings (targets)

| Setting | Value |
|---|---|
| Scripting backend | IL2CPP |
| Target architectures | ARM64 (ARMv7 optional for very low-end reach) |
| Minimum API level | 26 (Android 8.0), revisit with analytics |
| Target API level | The level Google Play currently requires for new apps/updates (check before each release) |
| Graphics APIs | Vulkan, OpenGLES3 fallback |
| Texture compression | ASTC |
| Managed stripping | Medium (with `link.xml` for SDK reflection) |
| App bundle | AAB with Play Asset Delivery if size requires |
| Orientation | Landscape (left/right) |

Signing: upload keystore kept **outside git** (`*.keystore`, `*.jks` are ignored); CI reads it from a
secret (base64) and passwords from secrets. Use Play App Signing.

Environment selection: one `EnvironmentConfigAsset` per environment; the build script picks
`Development`/`Staging`/`Production` by build profile, and Production builds fail if the asset has
developer tools on, plain HTTP, or Nakama's default server key (validated in `OnValidate`; add a build
preprocessor check in Phase 12).

## iOS preparation

Same codebase; IL2CPP; Sign in with Apple required if Google sign-in is offered; ATT prompt not needed while
there is no cross-app tracking; privacy manifest (`PrivacyInfo.xcprivacy`) declaring collected data;
build on macOS with Xcode via Unity Build Profiles or CI macOS runners.

## Servers

- **Backend:** Nakama 3.42.0 container + managed Postgres; secrets from a secret manager; TLS at the load
  balancer; console reachable only via VPN/allowlist; daily DB backups; logs to a central store.
- **Game servers:** Unity Linux dedicated-server build profile (headless), containerised, allocated per match
  by the fleet provider; `JOIN_TICKET_KEY` and `MATCH_RESULT_KEY` + Nakama `http_key` injected as secrets.

## CI

`.github/workflows/ci.yml`: core format/build/test; backend typecheck, unit tests, and integration tests
against docker compose with per-run random secrets. **CI for Unity** (to add with the project): GameCI
test runner and builder (or Unity Build Automation) with `UNITY_LICENSE`/`UNITY_EMAIL`/`UNITY_PASSWORD`
secrets; EditMode + PlayMode tests on every PR; Android AAB build on main.

## Production checklist (none of these are done yet)

- [ ] Unity project compiles with zero errors/warnings; all EditMode/PlayMode tests pass in CI
- [ ] Networking spike passed its exit criteria (NETWORKING.md); netcode integrated
- [ ] Backend integration suite green in CI; RPC fuzzing; load test of matchmaker and results
- [ ] Independent security review and backend penetration test; key rotation runbook
- [ ] Real-device validation on low/mid/high Android (performance budgets, thermal, battery, 30-min soak)
- [ ] Reconnect tested on real mobile networks (Wi-Fi ↔ 4G handover, backgrounding, calls)
- [ ] Accessibility: text scaling, colour-blind safe hazard tells, haptics/audio toggles, subtitles for cues
- [ ] Hindi strings reviewed by a native speaker; layout checked for Devanagari text expansion
- [ ] Privacy policy, terms, Play data-safety form, age rating questionnaire (IARC), legal review for minors
- [ ] Monitoring/alerting for Nakama and game servers; crash reporting in the client
- [ ] Closed testing track with real testers (target: 100 testers, 30 returning) before open release
- [ ] Release build signed with the upload key; Production environment asset verified; store listing assets
