# Security, anti-cheat, moderation and privacy

This is a design + implementation record, **not** a completed security review. A production launch needs
an independent review, penetration test of the backend, and real-device testing (see the checklist in
BUILD_AND_RELEASE.md).

## Threat model and controls

| Threat | Control | Where | Status |
|---|---|---|---|
| Client fakes score, placement, currency, XP or inventory | Clients send only input; results come from the game server; rewards computed by backend; profile/inventory/wallet/leaderboard not client-writable | core `MatchSession`; backend `results.ts`, storage `permissionWrite: 0`, authoritative leaderboard | Core tested; storage-write rejection covered by integration test (written, not run) |
| Forged or replayed match results | HMAC-SHA256 over canonical JSON with `MATCH_RESULT_KEY`; `http_key` S2S call only; create-only write per match id (idempotent); points re-derived from placements; only backend-assigned players rewarded | `results.ts`, `MatchResultSigner` | Unit tested (signature, validation); end-to-end in integration test (not run) |
| Joining matches you were not placed in | Join ticket HMAC (match id, user id, 120 s expiry) verified by the game server | `JoinTicketCodec`, `tickets.ts` | Tested in C# and TS with a shared vector |
| Speed hacks, teleport, packet replay, malformed input | `InputSanitizer` (sequence, bits, clamp, emote rate limit), cooldowns in `MovementModel`, `MovementValidator` + `AntiCheatLedger` (revert + strikes) on authoritative positions | core | Tested (`AntiCheatTests`); zero false positives across a 40-match soak |
| Skipping course sections | Checkpoints must be touched in order; finish requires all | `EscapeTheClassroomRules` | Tested |
| Purchase race / double spend | Atomic `multiUpdate` with storage version + wallet debit | `shop.ts` | Concurrency test written (8 parallel buys → 1 succeeds), not run |
| Coin farming | Daily match-coin cap, reduced rewards for tiny lobbies, abandoned = no reward | `economy.ts` | Unit tested |
| Room code guessing | 31^6 ≈ 887M codes, rejection sampling, join attempts rate-limited (60/day), rooms expire after 2 h | `rooms.ts` | Unit tested (format); limits in integration test |
| Offensive / impersonating names | ASCII-only (blocks homoglyphs), reserved staff names, leetspeak-normalised blocklist (EN + romanised Hindi seed list), rename limit | `names.ts` | Unit tested; **list must be expanded** |
| Harassment via chat | Free-text chat disabled server-side; communication via preset quick-chat/emotes through the game server; mute (client), block, report | `moderation.ts` | Implemented; quick-chat UI planned |
| Secrets leakage | No secrets in repo; `.env` ignored; runtime fails closed on short/placeholder keys; client config holds no secrets | `.gitignore`, `requireSecret` | Done |
| Abuse of RPCs | Payload size limits, strict JSON object parsing, per-user daily rate limits on rename/report/room create/join/practice | `util.ts` | Unit tested |

## Moderation

- **Report** (cheating, offensive name, harassment, griefing, other) → stored server-side with match id;
  20 per reporter per day. Moderators review in the Nakama console (collection `reports`). The game server's
  `AntiCheatLedger` flags should be attached to the stored match result for context (planned).
- **Block** uses Nakama's friend-block state: blocked players cannot join your private rooms. **Mute** is
  local. Planned: avoid matchmaking blocked pairs together where population allows.
- **Sanctions** (planned): rename enforcement, temporary matchmaking ban, account ban (`nk.usersBanId`).

## Privacy and age-appropriate design

- Audience 14–28 means many players are minors. Defaults: no free-text chat, no public profile data beyond
  display name, level and cosmetics, analytics **off** by default.
- **Age gate:** onboarding asks for age; only a band is stored (`13-17` or `18+`). Under 13: online play is
  refused in the client and the server rejects the band. Teens cannot opt in to analytics; adults opt in
  explicitly. (Legal review needed for COPPA, GDPR-K and India's DPDP Act requirements on verifiable parental
  consent for under-18 users before launch in each market.)
- **Data minimisation:** device id for guest auth, display name, gameplay stats. Analytics events are
  allowlisted names/properties only, pseudonymous subject hash with a secret salt, no free text.
- **Deletion:** `account_delete` RPC (explicit confirmation) deletes the account and its data.
- **No dark patterns:** no loot boxes or randomised paid rewards, no pay-to-win, no countdown pressure to
  spend, no premium currency in the MVP. Cosmetics have no gameplay fields (enforced by a test in C# and TS).

## Open items before launch

1. Independent security review of `backend/nakama/src` and the game-server integration.
2. Run and pass the integration suite in CI; add fuzzing of RPC payloads.
3. Key rotation procedure for `JOIN_TICKET_KEY` / `MATCH_RESULT_KEY` (support two active keys).
4. TLS termination and rate limiting at the edge (load balancer / API gateway) for Nakama.
5. Expand name blocklist per locale with a maintained list; add display-name review queue.
6. Privacy policy, terms, store data-safety forms; legal review for minors in target markets.
7. Obfuscation/integrity checks for the client are low priority because of server authority; Play Integrity
   API to raise the bar for modified clients.
