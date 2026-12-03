// Server-to-server match result ingestion. Only the dedicated game server (holding the runtime http_key AND
// the result signing key) can call this. Rewards are computed here from placements; the payload never
// contains XP, coins or inventory.

interface ResultPlayer { id: string; bot: boolean; abandoned: boolean; placement: number; points: number; rounds: number[] }
interface ResultPayload { v: number; matchId: string; region: string; endedAt: number; modes: string[]; players: ResultPlayer[] }

function validateResult(r: any): ResultPayload {
  const bad = function (why: string): never { return fail(nkruntime.Codes.INVALID_ARGUMENT, 'invalid result: ' + why); };
  if (!r || r.v !== 1) bad('version');
  if (!isString(r.matchId, 1, 64)) bad('matchId');
  if (!Array.isArray(r.modes) || r.modes.length < 1 || r.modes.length > 5) bad('modes');
  if (!Array.isArray(r.players) || r.players.length < 1 || r.players.length > MAX_PLAYERS) bad('players');
  const seen: string[] = [];
  for (let i = 0; i < r.players.length; i++) {
    const p = r.players[i];
    if (!p || !isString(p.id, 1, 64)) bad('player id');
    if (indexOfStr(seen, p.id) >= 0) bad('duplicate player');
    seen.push(p.id);
    if (typeof p.bot !== 'boolean' || typeof p.abandoned !== 'boolean') bad('flags');
    if (!isInt(p.placement, 1, MAX_PLAYERS)) bad('placement');
    if (!Array.isArray(p.rounds) || p.rounds.length > r.modes.length) bad('rounds');
    for (let k = 0; k < p.rounds.length; k++) if (!isInt(p.rounds[k], 1, MAX_PLAYERS)) bad('round placement');
    // Points are re-derived from placements by the same table the game server uses; mismatches are rejected.
    if (!isInt(p.points, 0, 12 * 5) || p.points !== pointsFromRounds(p.rounds)) bad('points');
  }
  return r as ResultPayload;
}

const POINTS_BY_PLACEMENT = [12, 10, 8, 7, 6, 5, 4, 3, 2, 2, 1, 1];

function pointsFromRounds(rounds: number[]): number {
  let total = 0;
  for (let i = 0; i < rounds.length; i++) total += POINTS_BY_PLACEMENT[Math.min(rounds[i], POINTS_BY_PLACEMENT.length) - 1];
  return total;
}

const rpcMatchResultSubmit: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  requireServerCaller(ctx);
  const body = parsePayload(payload, 16384);
  if (typeof body.result !== 'string') fail(nkruntime.Codes.INVALID_ARGUMENT, 'result must be the canonical JSON string');
  if (!verifyResultSignature(nk, requireSecret(ctx, 'MATCH_RESULT_KEY'), body.result, body.sig)) {
    logger.warn('rejected match result with bad signature');
    fail(nkruntime.Codes.PERMISSION_DENIED, 'bad signature');
  }
  let parsed: any;
  try { parsed = JSON.parse(body.result); } catch (e) { fail(nkruntime.Codes.INVALID_ARGUMENT, 'result is not JSON'); }
  const result = validateResult(parsed);

  // Idempotency: a match is rewarded once, even if the server retries the submission.
  try {
    nk.storageWrite([{ collection: COLLECTION_MATCH_RESULTS, key: result.matchId, userId: SYSTEM_USER_ID, value: result, version: '*', permissionRead: 0, permissionWrite: 0 }]);
  } catch (e) {
    return JSON.stringify({ duplicate: true, matchId: result.matchId });
  }

  const humans = result.players.filter(function (p) { return !p.bot; });
  const granted: { [id: string]: MatchReward } = {};
  for (let i = 0; i < humans.length; i++) {
    const p = humans[i];
    const a = readAssignment(nk, p.id);
    if (!a || a.matchId !== result.matchId) {
      // Defense in depth: only players the backend placed in this match can be rewarded by it.
      logger.warn('result for match %s lists unassigned player %s; skipped', result.matchId, p.id);
      continue;
    }
    const reward = computeMatchReward(p.placement, p.points, result.players.length, p.abandoned);
    let coinsGranted = 0;
    let levelUps = 0;
    for (let attempt = 0; attempt < 5; attempt++) {
      const cur = readProfile(nk, p.id);
      const s = cur.value;
      const today = dayKey(nowSec());
      if (s.coinDay !== today) { s.coinDay = today; s.coinsToday = 0; }
      const before = levelForXp(s.xp).level;
      coinsGranted = applyDailyCoinCap(s.coinsToday, reward.coins);
      s.coinsToday += coinsGranted;
      s.xp += reward.xp;
      s.matches += p.abandoned ? 0 : 1;
      if (reward.won) s.wins += 1;
      levelUps = levelForXp(s.xp).level - before;
      const finished: Assignment = { matchId: a.matchId, address: a.address, port: a.port, region: a.region, source: a.source, expiresAt: a.expiresAt, finished: true };
      const coins = coinsGranted + levelUps * LEVEL_UP_COINS;
      try {
        nk.multiUpdate(null, [profileWrite(p.id, s, cur.version), assignmentWrite(p.id, finished)], null,
          coins > 0 ? [{ userId: p.id, changeset: { coins: coins }, metadata: { reason: 'match', matchId: result.matchId } }] : null, true);
        break;
      } catch (e) {
        if (attempt === 4) logger.error('reward write failed for %s in %s', p.id, result.matchId);
      }
    }
    if (reward.fame > 0) {
      const acc = nk.accountGetId(p.id);
      nk.leaderboardRecordWrite(LEADERBOARD_WEEKLY, p.id, acc.user.username, reward.fame, 0, undefined, nkruntime.OverrideOperator.INCREMENTAL);
    }
    granted[p.id] = { xp: reward.xp, coins: coinsGranted + levelUps * LEVEL_UP_COINS, fame: reward.fame, won: reward.won };
    nk.notificationSend(p.id, 'match_rewards', { matchId: result.matchId, reward: granted[p.id], levelUps: levelUps }, 102, null, true);
  }
  return JSON.stringify({ duplicate: false, matchId: result.matchId, rewarded: granted });
};
