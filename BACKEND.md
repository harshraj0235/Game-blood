# Backend

## Choice: Nakama (open-source game server, v3.42.0) with a TypeScript runtime

| Option | Pros | Cons |
|---|---|---|
| **Nakama (self-hosted or Heroic Cloud)** | Open source; device/Google/Apple auth; storage with per-object permissions; wallets with ledger; authoritative leaderboards; friends/blocks; matchmaker; notifications; server runtime in TS/Go/Lua; Postgres | You operate it (or pay for managed); multi-node clustering is a managed/enterprise feature (verify current terms) |
| Unity Gaming Services | First-party, Cloud Code, Economy, Leaderboards | Vendor lock-in; logic split across many services |
| PlayFab | Mature LiveOps | Vendor lock-in; pricing at scale |
| Custom (e.g. ASP.NET + Postgres) | Full control | Must build auth, social, matchmaker, security from scratch |

Nakama keeps the backend replaceable (the client depends only on `IBackendService`) and lets the security
rules live in one reviewed server codebase. Versions verified in this environment: server `v3.42.0`
(GitHub release), runtime types `nakama-common v1.49.0` (the version that server's `go.mod` pins), Docker
image tag `heroiclabs/nakama:3.42.0`.

## Data model

| Collection / feature | Owner | Client read | Client write | Contents |
|---|---|---|---|---|
| `profile/state` | player | yes | **no** | xp, wins, matches, flags, equipped, age band, consent, daily coin counter |
| `inventory/owned` | player | yes | **no** | purchased + default item ids (level unlocks are derived) |
| `assignment/current` | player | **no** | **no** | match id, server address, expiry, finished flag |
| `rooms/<CODE>` | system | no | no | host, members, status, match id |
| `match_results/<matchId>` | system | no | no | accepted results (idempotency + audit) |
| `reports/<uuid>` | system | no | no | reporter, reported, reason, match, status |
| `rate_limit/<action>` | player | no | no | daily counters |
| Wallet `coins` | player | via profile | **no** | soft currency, ledger enabled |
| Leaderboard `weekly_fame` | — | via RPC | **no** (authoritative) | resets Mondays 00:00 UTC |

## RPCs (`backend/nakama/src`)

| RPC | Caller | Purpose |
|---|---|---|
| `profile_get`, `profile_set_name`, `onboarding_complete`, `tutorial_complete` | player | profile & onboarding (name policy, age band only) |
| `privacy_set_consent`, `account_delete` | player | opt-in analytics (adults only), account deletion |
| `catalog_list`, `cosmetic_purchase`, `cosmetic_equip` | player | cosmetics; purchase is atomic (`multiUpdate`: inventory version + wallet debit) |
| `leaderboard_get` | player | global or friends weekly board |
| `room_create`, `room_join`, `room_leave`, `room_start` | player | private rooms; host-only start; blocked players cannot join; join attempts rate-limited |
| `match_practice`, `match_active` | player | solo-with-bots match; reconnect lookup with fresh ticket |
| `match_result_submit` | **game server only** (`http_key`, no session) | HMAC-verified results → rewards, leaderboard, notifications |
| `report_player`, `block_player`, `unblock_player`, `blocked_list` | player | safety |
| `analytics_track` | player | allowlisted events, consent-gated, pseudonymous |

Hooks: `beforeAuthenticateDevice` (device id length; usernames server-generated),
`afterAuthenticateDevice` (initial profile/inventory), `beforeMatchmakerAdd` (clamp to 2–12, no client
query/properties), `matchmakerMatched` (allocate + assign + notify), `ChannelJoin` before-hook (free-text chat
disabled).

## Economy rules (`economy.ts`)

- XP = `(50 + 5·points + 50 if win) × size factor`; coins = `(20 + 2·points + 30 if win) × size factor`;
  size factor 0.75 for results with fewer than 8 participants (bots count; discourages farming in tiny rooms).
- Level curve `xpToNext(level) = 300 + 75·(level−1)`, cap 100; +100 coins per level up.
- Daily match-coin cap 800 (anti-farming); XP is not capped.
- Abandoned players and bots receive nothing. Same formula for everyone; nothing purchasable affects it.

## Environments

| Env | Config | Notes |
|---|---|---|
| development | `config/base.yml` + `config/dev.yml` | docker compose, static game server `127.0.0.1:7777` |
| staging | `base.yml` + `staging.yml` | static allocator address injected at deploy |
| production | `base.yml` + `production.yml` | fleet allocator required; fails closed until implemented |

Secrets (never in git): `NAKAMA_SERVER_KEY` (public client key, still rotated per env), `NAKAMA_HTTP_KEY`,
session/refresh encryption keys, console credentials + signing key, `JOIN_TICKET_KEY`, `MATCH_RESULT_KEY`,
`ANALYTICS_SALT`, database password. Local: `backend/nakama/.env` from `.env.example`. Deployed: a secret
manager. The runtime refuses to sign/verify with keys shorter than 32 chars or containing `CHANGE_ME`.

## Run locally

```bash
cd backend/nakama && npm ci && npm run build
```
```bash
cp .env.example .env   # then replace every value: openssl rand -hex 32
```
```bash
docker compose up -d --wait
```
```bash
set -a; . ./.env; set +a; npm run test:integration
```

## Not done yet

- Google Play Games / Sign in with Apple linking (Nakama supports both; needs client plugins + console setup).
- Friends UI flows (Nakama friends API is available; invite links/deep links not built).
- Fleet allocator for production; moderation dashboard beyond the Nakama console; backups/monitoring.
- Analytics forwarding from structured logs to a warehouse.
