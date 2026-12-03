// Live integration tests against a running Nakama with this runtime loaded (docker compose up).
// Required env: NAKAMA_URL (default http://127.0.0.1:7350), NAKAMA_SERVER_KEY, NAKAMA_HTTP_KEY,
// JOIN_TICKET_KEY, MATCH_RESULT_KEY. Run: npm run test:integration
import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createHmac, randomUUID } from 'node:crypto';

const URL_BASE = process.env.NAKAMA_URL || 'http://127.0.0.1:7350';
const SERVER_KEY = need('NAKAMA_SERVER_KEY');
const HTTP_KEY = need('NAKAMA_HTTP_KEY');
const TICKET_KEY = need('JOIN_TICKET_KEY');
const RESULT_KEY = need('MATCH_RESULT_KEY');

function need(name) {
  const v = process.env[name];
  if (!v) throw new Error(`missing env ${name}`);
  return v;
}

const b64url = (buf) => Buffer.from(buf).toString('base64').replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');

async function auth(deviceId = 'it-' + randomUUID()) {
  const res = await fetch(`${URL_BASE}/v2/account/authenticate/device?create=true`, {
    method: 'POST',
    headers: { Authorization: 'Basic ' + Buffer.from(SERVER_KEY + ':').toString('base64'), 'Content-Type': 'application/json' },
    body: JSON.stringify({ id: deviceId }),
  });
  const body = await res.json();
  if (!res.ok) throw Object.assign(new Error('auth failed'), { status: res.status, body });
  const userId = JSON.parse(Buffer.from(body.token.split('.')[1], 'base64url').toString()).uid;
  return { token: body.token, userId };
}

async function rpc(session, id, payload = {}) {
  const res = await fetch(`${URL_BASE}/v2/rpc/${id}`, {
    method: 'POST',
    headers: { Authorization: 'Bearer ' + session.token, 'Content-Type': 'application/json' },
    body: JSON.stringify(JSON.stringify(payload)),
  });
  const body = await res.json();
  if (!res.ok) return { ok: false, status: res.status, code: body.code, message: body.message };
  return { ok: true, data: body.payload ? JSON.parse(body.payload) : {} };
}

async function s2s(id, rawPayload) {
  const res = await fetch(`${URL_BASE}/v2/rpc/${id}?http_key=${encodeURIComponent(HTTP_KEY)}`, {
    method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(rawPayload),
  });
  const body = await res.json();
  if (!res.ok) return { ok: false, status: res.status, code: body.code, message: body.message };
  return { ok: true, data: JSON.parse(body.payload) };
}

const POINTS = [12, 10, 8, 7, 6, 5, 4, 3, 2, 2, 1, 1];
function canonicalResult(matchId, players) {
  // Must byte-match MatchResult.ToCanonicalJson() in the C# core.
  const ps = players.map((p) => `{"id":${JSON.stringify(p.id)},"bot":${p.bot},"abandoned":${p.abandoned},"placement":${p.placement},"points":${p.rounds.reduce((s, r) => s + POINTS[Math.min(r, 12) - 1], 0)},"rounds":[${p.rounds.join(',')}]}`);
  return `{"v":1,"matchId":${JSON.stringify(matchId)},"region":"dev","endedAt":1,"modes":["escape_classroom","teacher_coming","crazy_obstacle_race"],"players":[${ps.join(',')}]}`;
}
const sign = (json, key = RESULT_KEY) => b64url(createHmac('sha256', key).update(json).digest());

function verifyTicket(ticket, matchId, userId) {
  const [p, s] = ticket.split('.');
  const payload = Buffer.from(p, 'base64url').toString();
  assert.equal(s, b64url(createHmac('sha256', TICKET_KEY).update(payload).digest()), 'ticket signature');
  const [v, m, u, exp] = payload.split('|');
  assert.equal(v, 'v1'); assert.equal(m, matchId); assert.equal(u, userId);
  assert.ok(Number(exp) > Date.now() / 1000);
}

async function practiceMatch(session) {
  const r = await rpc(session, 'match_practice');
  assert.ok(r.ok, JSON.stringify(r));
  return r.data;
}

test('new account gets safe defaults', async () => {
  const s = await auth();
  const p = (await rpc(s, 'profile_get')).data;
  assert.equal(p.level, 1);
  assert.equal(p.coins, 0);
  assert.equal(p.analyticsConsent, false);
  assert.ok(p.owned.includes('char_tara') && p.owned.includes('char_bunty'));
  assert.ok(!p.owned.includes('char_arjun'));
});

test('short device ids are rejected', async () => {
  await assert.rejects(auth('short'), (e) => e.status === 400);
});

test('display name policy is enforced server-side', async () => {
  const s = await auth();
  assert.equal((await rpc(s, 'profile_set_name', { displayName: 'Admin' })).ok, false);
  assert.equal((await rpc(s, 'profile_set_name', { displayName: 'sh1t_head' })).ok, false);
  const ok = await rpc(s, 'profile_set_name', { displayName: 'Chalk_Champ' });
  assert.ok(ok.ok);
  assert.equal(ok.data.displayName, 'Chalk_Champ');
});

test('clients cannot submit results or write their own progression', async () => {
  const s = await auth();
  const json = canonicalResult('m-' + randomUUID(), [{ id: s.userId, bot: false, abandoned: false, placement: 1, rounds: [1, 1, 1] }]);
  const asClient = await rpc(s, 'match_result_submit', { result: json, sig: sign(json) });
  assert.equal(asClient.ok, false);
  assert.equal(asClient.status, 403);

  const write = await fetch(`${URL_BASE}/v2/storage`, {
    method: 'PUT', headers: { Authorization: 'Bearer ' + s.token, 'Content-Type': 'application/json' },
    body: JSON.stringify({ objects: [{ collection: 'profile', key: 'state', value: JSON.stringify({ xp: 999999 }) }] }),
  });
  assert.equal(write.ok, false, 'storage write to server-owned profile must fail');
  assert.equal((await rpc(s, 'profile_get')).data.xp, 0);
});

test('signed result grants rewards once; forged results are rejected', async () => {
  const s = await auth();
  const a = await practiceMatch(s);
  verifyTicket(a.joinTicket, a.matchId, s.userId);
  const players = [
    { id: s.userId, bot: false, abandoned: false, placement: 1, rounds: [1, 2, 1] },
    { id: 'bot-01', bot: true, abandoned: false, placement: 2, rounds: [2, 1, 2] },
  ];
  const json = canonicalResult(a.matchId, players);

  const forged = await s2s('match_result_submit', { result: json, sig: sign(json, 'x'.repeat(40)) });
  assert.equal(forged.ok, false);
  const tampered = await s2s('match_result_submit', { result: json.replace('"placement":1', '"placement":1 '), sig: sign(json) });
  assert.equal(tampered.ok, false);

  const ok = await s2s('match_result_submit', { result: json, sig: sign(json) });
  assert.ok(ok.ok, JSON.stringify(ok));
  assert.equal(ok.data.duplicate, false);
  const reward = ok.data.rewarded[s.userId];
  assert.ok(reward.xp > 0 && reward.coins > 0 && reward.won === true);
  assert.equal(ok.data.rewarded['bot-01'], undefined);

  const again = await s2s('match_result_submit', { result: json, sig: sign(json) });
  assert.equal(again.data.duplicate, true);

  const p = (await rpc(s, 'profile_get')).data;
  assert.equal(p.xp, reward.xp);
  assert.equal(p.coins, reward.coins);
  assert.equal(p.wins, 1);
  assert.equal(p.matchesPlayed, 1);
  assert.deepEqual((await rpc(s, 'match_active')).data, {}, 'finished match is no longer active');

  const lb = (await rpc(s, 'leaderboard_get', { scope: 'global', limit: 100 })).data;
  assert.ok(lb.entries.some((e) => e.userId === s.userId));
});

test('results cannot reward players the backend did not place in the match', async () => {
  const s = await auth();
  const victim = await auth();
  const a = await practiceMatch(s);
  const json = canonicalResult(a.matchId, [
    { id: s.userId, bot: false, abandoned: false, placement: 1, rounds: [1, 1, 1] },
    { id: victim.userId, bot: false, abandoned: false, placement: 2, rounds: [2, 2, 2] },
  ]);
  const res = await s2s('match_result_submit', { result: json, sig: sign(json) });
  assert.ok(res.ok);
  assert.equal(res.data.rewarded[victim.userId], undefined);
  assert.equal((await rpc(victim, 'profile_get')).data.xp, 0);
});

test('shop: coins required, no double purchase, equip only owned items', async () => {
  const s = await auth();
  assert.equal((await rpc(s, 'cosmetic_purchase', { itemId: 'char_arjun' })).ok, false, 'no coins yet');
  assert.equal((await rpc(s, 'cosmetic_purchase', { itemId: 'char_mihir' })).ok, false, 'level unlocks are not for sale');
  assert.equal((await rpc(s, 'cosmetic_equip', { itemIds: ['char_arjun'] })).ok, false, 'not owned');

  // Earn coins through several signed matches (each ~122 coins for a win in a 12-player result).
  for (let i = 0; i < 6; i++) {
    const a = await practiceMatch(s);
    const players = [{ id: s.userId, bot: false, abandoned: false, placement: 1, rounds: [1, 1, 1] }];
    for (let b = 1; b < 12; b++) players.push({ id: 'bot-' + b, bot: true, abandoned: false, placement: b + 1, rounds: [b + 1, b + 1, b + 1] });
    const json = canonicalResult(a.matchId, players);
    assert.ok((await s2s('match_result_submit', { result: json, sig: sign(json) })).ok);
  }
  const before = (await rpc(s, 'profile_get')).data.coins;
  assert.ok(before >= 600, 'coins ' + before);
  const buy = await rpc(s, 'cosmetic_purchase', { itemId: 'char_arjun' });
  assert.ok(buy.ok, JSON.stringify(buy));
  assert.equal(buy.data.coins, before - 600);
  assert.equal((await rpc(s, 'cosmetic_purchase', { itemId: 'char_arjun' })).ok, false, 'already owned');
  const eq = await rpc(s, 'cosmetic_equip', { itemIds: ['char_arjun', 'hat_paper_crown'] });
  assert.ok(eq.ok);
  assert.equal(eq.data.characterId, 'char_arjun');
  assert.equal((await rpc(s, 'cosmetic_equip', { itemIds: ['char_tara', 'char_bunty'] })).ok, false, 'one per slot');
});

test('concurrent purchases cannot overspend', async () => {
  const s = await auth();
  for (let i = 0; i < 6; i++) {
    const a = await practiceMatch(s);
    const players = [{ id: s.userId, bot: false, abandoned: false, placement: 1, rounds: [1, 1, 1] }];
    for (let b = 1; b < 12; b++) players.push({ id: 'bot-' + b, bot: true, abandoned: false, placement: b + 1, rounds: [b + 1, b + 1, b + 1] });
    const json = canonicalResult(a.matchId, players);
    await s2s('match_result_submit', { result: json, sig: sign(json) });
  }
  const coins = (await rpc(s, 'profile_get')).data.coins;
  const results = await Promise.all(Array.from({ length: 8 }, () => rpc(s, 'cosmetic_purchase', { itemId: 'char_arjun' })));
  assert.equal(results.filter((r) => r.ok).length, 1, 'exactly one purchase succeeds');
  assert.equal((await rpc(s, 'profile_get')).data.coins, coins - 600);
});

test('private rooms: join by code, host-only start, blocked players cannot join, reconnect returns a ticket', async () => {
  const host = await auth();
  const friend = await auth();
  const blocked = await auth();
  assert.ok((await rpc(host, 'block_player', { userId: blocked.userId })).ok);
  const room = (await rpc(host, 'room_create')).data;
  assert.match(room.code, /^[A-Z2-9]{6}$/);

  const joined = await rpc(friend, 'room_join', { code: room.code.toLowerCase() });
  assert.ok(joined.ok);
  assert.deepEqual(joined.data.memberIds.sort(), [host.userId, friend.userId].sort());
  assert.equal((await rpc(blocked, 'room_join', { code: room.code })).status, 404);
  assert.equal((await rpc(friend, 'room_start', { code: room.code })).status, 403);

  const started = await rpc(host, 'room_start', { code: room.code });
  assert.ok(started.ok, JSON.stringify(started));
  const rejoin = (await rpc(friend, 'match_active')).data;
  assert.equal(rejoin.matchId, started.data.matchId);
  verifyTicket(rejoin.joinTicket, rejoin.matchId, friend.userId);
  assert.equal((await rpc(friend, 'room_join', { code: room.code })).ok, false, 'started rooms are closed');
});

test('reports: validation and daily limit', async () => {
  const a = await auth();
  const b = await auth();
  assert.equal((await rpc(a, 'report_player', { userId: a.userId, reason: 'cheating' })).ok, false);
  assert.equal((await rpc(a, 'report_player', { userId: b.userId, reason: 'free text' })).ok, false);
  for (let i = 0; i < 20; i++) assert.ok((await rpc(a, 'report_player', { userId: b.userId, reason: 'griefing' })).ok);
  assert.equal((await rpc(a, 'report_player', { userId: b.userId, reason: 'griefing' })).status, 429);
});

test('analytics: opt-in only, adults only, allowlisted events', async () => {
  const teen = await auth();
  assert.ok((await rpc(teen, 'onboarding_complete', { ageBand: '13-17', analyticsConsent: true })).ok);
  assert.equal((await rpc(teen, 'profile_get')).data.analyticsConsent, false);
  assert.equal((await rpc(teen, 'privacy_set_consent', { analytics: true })).ok, false);
  assert.equal((await rpc(teen, 'analytics_track', { events: [{ name: 'match_started' }] })).data.accepted, 0);
  assert.equal((await rpc(teen, 'onboarding_complete', { ageBand: 'under13' })).ok, false);

  const adult = await auth();
  await rpc(adult, 'onboarding_complete', { ageBand: '18+', analyticsConsent: true });
  const r = await rpc(adult, 'analytics_track', { events: [{ name: 'match_started', props: { mode: 'escape_classroom', email: 'x@y.z' } }, { name: 'keylogger' }] });
  assert.equal(r.data.accepted, 1);
});

test('account deletion requires explicit confirmation', async () => {
  const s = await auth();
  assert.equal((await rpc(s, 'account_delete', {})).ok, false);
  assert.ok((await rpc(s, 'account_delete', { confirm: 'DELETE' })).ok);
  assert.equal((await rpc(s, 'profile_get')).ok, false);
});

function socket(session) {
  const ws = new WebSocket(`${URL_BASE.replace(/^http/, 'ws')}/ws?token=${session.token}&format=json`);
  const inbox = [];
  const waiters = [];
  ws.onmessage = (ev) => {
    const msg = JSON.parse(ev.data);
    inbox.push(msg);
    for (const w of waiters.splice(0)) w();
  };
  const opened = new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
  async function waitFor(pred, ms) {
    const end = Date.now() + ms;
    for (;;) {
      const hit = inbox.find(pred);
      if (hit) return hit;
      if (Date.now() > end) throw new Error('timeout waiting for socket message');
      await new Promise((r) => { waiters.push(r); setTimeout(r, 250); });
    }
  }
  return { ws, opened, waitFor, send: (o) => ws.send(JSON.stringify(o)) };
}

test('free-text chat channels are disabled', async () => {
  const s = await auth();
  const c = socket(s);
  await c.opened;
  c.send({ cid: '1', channel_join: { target: 'lobby', type: 1, persistence: false, hidden: false } });
  const reply = await c.waitFor((m) => m.cid === '1', 5000);
  assert.ok(reply.error, 'channel join must be rejected');
  c.ws.close();
});

test('matchmaker assigns both players to the same server match', { timeout: 60000 }, async () => {
  const a = await auth();
  const b = await auth();
  const ca = socket(a), cb = socket(b);
  await Promise.all([ca.opened, cb.opened]);
  // Clients ask for 1..12 players; the server hook clamps the request to 2..12.
  ca.send({ cid: '1', matchmaker_add: { min_count: 1, max_count: 12, query: '*' } });
  cb.send({ cid: '2', matchmaker_add: { min_count: 1, max_count: 12, query: '*' } });
  const isReady = (m) => m.notifications && m.notifications.notifications.some((n) => n.code === 100);
  const [na, nb] = await Promise.all([ca.waitFor(isReady, 50000), cb.waitFor(isReady, 50000)]);
  const ga = JSON.parse(na.notifications.notifications.find((n) => n.code === 100).content);
  const gb = JSON.parse(nb.notifications.notifications.find((n) => n.code === 100).content);
  assert.equal(ga.matchId, gb.matchId);
  verifyTicket(ga.joinTicket, ga.matchId, a.userId);
  verifyTicket(gb.joinTicket, gb.matchId, b.userId);
  ca.ws.close(); cb.ws.close();
});
