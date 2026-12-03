// Progression and rewards. Pure functions (no nk access) so they are unit-tested directly.
// Rewards are computed only here, on the server, from a game-server-signed match result.

const LEVEL_CAP = 100;
const DAILY_MATCH_COIN_CAP = 800;
const LEVEL_UP_COINS = 100;

function xpToNext(level: number): number {
  return 300 + 75 * (level - 1);
}

/** Returns level (1-based) and progress for a total XP amount. */
function levelForXp(totalXp: number): { level: number; xpIntoLevel: number; xpForNext: number } {
  let level = 1;
  let remaining = Math.max(0, Math.floor(totalXp));
  while (level < LEVEL_CAP && remaining >= xpToNext(level)) {
    remaining -= xpToNext(level);
    level++;
  }
  return { level: level, xpIntoLevel: remaining, xpForNext: level >= LEVEL_CAP ? 0 : xpToNext(level) };
}

interface MatchReward {
  xp: number;
  coins: number;
  fame: number;
  won: boolean;
}

/**
 * Same formula for everyone: no purchase, cosmetic or streak changes it. Abandoned players and bots get nothing.
 * `points` is the server-tallied match points (3 rounds: 3..36).
 */
function computeMatchReward(placement: number, points: number, playerCount: number, abandoned: boolean): MatchReward {
  if (abandoned) return { xp: 0, coins: 0, fame: 0, won: false };
  const p = Math.max(0, Math.min(60, Math.floor(points)));
  const won = placement === 1;
  // Small matches (private rooms with few humans) still reward, but slightly less, to discourage farming.
  const sizeFactor = playerCount >= 8 ? 1 : 0.75;
  const xp = Math.round((50 + 5 * p + (won ? 50 : 0)) * sizeFactor);
  const coins = Math.round((20 + 2 * p + (won ? 30 : 0)) * sizeFactor);
  return { xp: xp, coins: coins, fame: p + (won ? 10 : 0), won: won };
}

/** Applies the daily match-coin cap (anti-farming). Returns coins actually granted. */
function applyDailyCoinCap(coinsEarnedToday: number, reward: number): number {
  return Math.max(0, Math.min(reward, DAILY_MATCH_COIN_CAP - coinsEarnedToday));
}
