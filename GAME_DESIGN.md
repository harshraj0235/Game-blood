# Game design: Last Bench Legends

A colourful, funny, competitive 3D party game set in an original school ("Sunrise Senior Secondary").
8–12 players, 3–5 minute matches, players aged 14–28, free to play with cosmetic-only purchases.

## Core loop

Lobby → Quick Match / Private Room → three short rounds (one per mode) → results (placement, XP, coins) →
unlock / buy cosmetics → leaderboards → invite friends → play again.

Every player plays every round (no elimination between rounds). Round placements give points
(12, 10, 8, 7, 6, 5, 4, 3, 2, 2, 1, 1); the highest total wins. Casual players always get three rounds of play.

## Controls (mobile, landscape)

Left: floating virtual joystick. Right: Jump (large), Dive (medium), Emote (small). Drag on the right half
to orbit the camera. Haptics on jump/land/hit (toggle). All actions also bound for controller/keyboard in
editor builds. Inputs are camera-relative on the client and sent world-space to the server.

## Movement (shared tuning, `MovementConfig`)

Run 6.5 m/s · jump 7.8 m/s (≈0.65 s air time, clears 3.5 m gaps at full speed) · dive 9.5 m/s burst with
1.25 s cooldown and 0.6 s recovery · coyote time 0.1 s · no air jumps. Identical for every character and
cosmetic.

## MVP modes (implemented in `com.lastbench.core`, tested headless)

### 1. Escape the Classroom (race)
Race out of the classroom along an 80 m course: broken floorboards (2.5 m gap), bench maze, cable trench,
corridor exit. Three checkpoints must be touched in order; falling respawns at the last one. Ends when 75 % of
players finish, 30 s after the first finisher, or at 150 s. Placement by finish order, then progress.

### 2. Teacher Is Coming! (stealth / red-light)
Sneak down the staff-room corridor, collect 3 homework pages, reach the exit. The teacher cycles
Calm (2–4.5 s, seeded) → Warning (footsteps + screen cue, 1.2 s) → Watching (2.5 s). After a 0.35 s grace,
anyone visible and moving faster than 0.75 m/s is caught and sent back to the start (pages kept). Lockers and
desks are hide zones. Ends at 75 % finished, 30 s after first finisher, or 150 s.

### 3. Crazy Obstacle Race (survival)
Survive on an 8×8 tile gym floor over the foam pit. Tiles shake (1.5 s warning) then drop on a seeded schedule
that speeds up every 15 s. From difficulty 1 the janitor's spinning broom ("Duster Sweep") sweeps the floor:
jump over it or get knocked away. Falling eliminates. Ends when 25 % remain or at 120 s; survivors share 1st.

Balance check (bots, 40 seeded matches): every match completes in < 8 min of simulated time, every survival
round eliminates players, typical survival round 50–80 s ending with ~3 survivors.

### Post-MVP modes
- **Canteen Rush:** collect and deliver food orders to tables (teams of 2–3).
- **Brain Battle:** quick-fire puzzles on stepping tiles (wrong answer tiles drop).

## Characters (original)

| Id | Name | Personality / look | Unlock |
|---|---|---|---|
| `char_tara` | Topper Tara | glasses, neat braid, always prepared | default |
| `char_bunty` | Backbencher Bunty | messy hair, untucked shirt, permanent grin | default |
| `char_mihir` | Monitor Mihir | badge, clipboard, rule-follower | level 3 |
| `char_simran` | Sporty Simran | track jacket, headband | level 5 |
| `char_arjun` | Artist Arjun | paint-stained apron, beret | 600 coins |

All share one rig and hitbox. Cosmetics: hats, outfits, backpacks, emotes, trails (see `catalog.ts`).

## Art direction (original)

Chunky low-poly, soft rounded shapes, saturated "school-supplies" palette (chalkboard green, notebook blue,
highlighter yellow, eraser pink), baked lighting + one real-time directional light, outlines via inverted hull
only on characters. Readable silhouettes at small screen sizes, big hazard tells (shake + colour + sound).
No real school logos, brands, copyrighted characters or music. Placeholder: greybox primitives with the palette.

## Bots

Server bots fill empty seats, stand in for disconnected players and power tests. Profiles easy/normal/hard
vary reaction time (0.25–0.6 s), steering noise, late-reaction chance and hazard-jump miss chance. They obey
the same input rules as humans. Bots are labelled as bots in the results screen.

## Progression and economy (fair, no pressure)

XP from every completed match; level curve 300 + 75 per level. Coins from matches (daily cap 800) and level
ups. Level unlocks give free items. No loot boxes, no paid currency in MVP, nothing purchasable affects
gameplay. Weekly "fame" leaderboard (global and friends). Planned (Phase 9+): daily/weekly challenges with
no streak-loss punishment, achievements, seasonal cosmetics that are earnable through play.

## Social

Private rooms with 6-character codes (share via system share sheet), friends (Nakama friends), report/block/
mute, quick-chat phrases and emotes only (no free text).

## Screens

Splash → Age gate & consent → Guest login (Google/Apple linking later) → Tutorial (practice vs bots) → Main
lobby (character, Play, rewards) → Play (Quick Match / Private Room) → Matchmaking → In-game HUD → Round
results → Match results → Shop / Wardrobe → Profile → Friends → Leaderboard → Settings (audio, controls,
graphics tier, language EN/HI, privacy, delete account).
