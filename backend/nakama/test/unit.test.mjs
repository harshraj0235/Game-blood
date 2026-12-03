import { test } from 'node:test';
import assert from 'node:assert/strict';
import { loadRuntime, fakeNk } from './load-runtime.mjs';

const rt = loadRuntime();
const nk = fakeNk();
const KEY = 'test-only-key-not-a-secret-0123456789';

test('InitModule is a global function (Nakama entrypoint)', () => {
  assert.equal(typeof rt.InitModule, 'function');
});

test('level curve', () => {
  assert.deepEqual({ ...rt.levelForXp(0) }, { level: 1, xpIntoLevel: 0, xpForNext: 300 });
  assert.equal(rt.levelForXp(299).level, 1);
  assert.equal(rt.levelForXp(300).level, 2);
  assert.equal(rt.levelForXp(300 + 375).level, 3);
  assert.equal(rt.levelForXp(-50).level, 1);
  assert.equal(rt.levelForXp(1e12).level, 100);
  assert.equal(rt.levelForXp(1e12).xpForNext, 0);
});

test('rewards: same formula for everyone, nothing for abandoning', () => {
  const win = rt.computeMatchReward(1, 36, 12, false);
  assert.deepEqual({ ...win }, { xp: 280, coins: 122, fame: 46, won: true });
  const last = rt.computeMatchReward(12, 3, 12, false);
  assert.equal(last.won, false);
  assert.ok(last.xp > 0 && last.coins > 0, 'everyone who finishes earns something');
  assert.deepEqual({ ...rt.computeMatchReward(1, 36, 12, true) }, { xp: 0, coins: 0, fame: 0, won: false });
  // Tiny lobbies pay less (anti-farming).
  assert.ok(rt.computeMatchReward(1, 36, 2, false).coins < win.coins);
  // Out-of-range points are clamped.
  assert.equal(rt.computeMatchReward(1, 10_000, 12, false).xp, rt.computeMatchReward(1, 60, 12, false).xp);
});

test('daily coin cap', () => {
  assert.equal(rt.applyDailyCoinCap(0, 100), 100);
  assert.equal(rt.applyDailyCoinCap(750, 100), 50);
  assert.equal(rt.applyDailyCoinCap(800, 100), 0);
  assert.equal(rt.applyDailyCoinCap(900, 100), 0);
});

test('display names', () => {
  assert.equal(rt.validateDisplayName('Backbencher_7'), null);
  for (const bad of ['ab', 'a'.repeat(17), 'has space', 'Ｔａｒａ', 'Admin', 'adm1n_x', 'm0d3rator', 'sh1tlord', 'xXfuckXx', 'chutiya99', 42, null]) {
    assert.notEqual(rt.validateDisplayName(bad), null, String(bad));
  }
});

test('catalog: unique ids, five characters, defaults free, cosmetics only', () => {
  const ids = rt.CATALOG.map((i) => i.id);
  assert.equal(new Set(ids).size, ids.length);
  assert.equal(rt.CATALOG.filter((i) => i.slot === 'character').length, 5);
  for (const it of rt.CATALOG) {
    assert.deepEqual(Object.keys(it).sort(), ['id', 'isDefault', 'priceCoins', 'slot', 'unlockLevel']);
    if (it.isDefault) assert.equal(it.priceCoins, 0);
  }
});

test('join ticket matches the C# implementation (shared vector)', () => {
  const token = rt.issueJoinTicket(nk, KEY, 'match-42', 'user-7', 1800000000);
  // Same constant as game/dotnet/LastBench.Core.Tests/MatchTests.cs TokenTests.SharedVector.
  assert.equal(token, 'djF8bWF0Y2gtNDJ8dXNlci03fDE4MDAwMDAwMDA.BNqZkie-MFCSxGVdBaJFU6rXOxXRnU62XxCZJLCUx5w');
});

test('result signature verification', () => {
  const json = '{"v":1,"matchId":"m1"}';
  const sig = nk.base64UrlEncode(nk.hmacSha256Hash(json, KEY), false);
  assert.equal(rt.verifyResultSignature(nk, KEY, json, sig), true);
  assert.equal(rt.verifyResultSignature(nk, KEY, json.replace('m1', 'm2'), sig), false);
  assert.equal(rt.verifyResultSignature(nk, 'other-key', json, sig), false);
  assert.equal(rt.verifyResultSignature(nk, KEY, json, undefined), false);
});

function result(players) {
  return { v: 1, matchId: 'm1', region: 'dev', endedAt: 1, modes: ['a', 'b', 'c'], players };
}
const P = (id, rounds, extra = {}) => ({ id, bot: false, abandoned: false, placement: 1, points: rt.pointsFromRounds(rounds), rounds, ...extra });

test('result validation rejects tampering', () => {
  assert.ok(rt.validateResult(result([P('u1', [1, 2, 3])])));
  const expectInvalid = (r) => assert.throws(() => rt.validateResult(r), (e) => e.code === 3);
  expectInvalid(result([{ ...P('u1', [1, 1, 1]), points: 99 }]));          // inflated points
  expectInvalid(result([P('u1', [1]), P('u1', [2])]));                       // duplicate player
  expectInvalid(result([P('u1', [0, 1, 1])]));                                // placement 0
  expectInvalid(result([P('u1', [1, 1, 1, 1])]));                             // more rounds than modes
  expectInvalid(result(Array.from({ length: 13 }, (_, i) => P('u' + i, [1])))); // > 12 players
  expectInvalid({ ...result([P('u1', [1])]), v: 2 });
  expectInvalid(result([{ ...P('u1', [1]), bot: 'no' }]));
});

test('points table matches the C# MatchConfig default', () => {
  assert.equal(rt.pointsFromRounds([1, 1, 1]), 36);
  assert.equal(rt.pointsFromRounds([12, 12, 12]), 3);
  assert.equal(rt.pointsFromRounds([2, 5, 9]), 10 + 6 + 2);
});

test('room codes: alphabet, length, normalisation', () => {
  const seen = new Set();
  for (let i = 0; i < 2000; i++) {
    const c = rt.generateRoomCode(nk);
    assert.match(c, /^[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{6}$/);
    seen.add(c);
  }
  assert.ok(seen.size > 1990, 'codes should rarely collide');
  assert.equal(rt.normalizeRoomCode(' abc-def '.replace(/ /g, '')), 'ABCDEF');
  assert.throws(() => rt.normalizeRoomCode('ABCDE0'), (e) => e.code === 3); // 0 is not in the alphabet
  assert.throws(() => rt.normalizeRoomCode('ABC'), (e) => e.code === 3);
});

test('parsePayload rejects non-objects and oversize input', () => {
  assert.deepEqual({ ...rt.parsePayload('{"a":1}') }, { a: 1 });
  assert.deepEqual({ ...rt.parsePayload('') }, {});
  for (const bad of ['[1]', 'null', '"x"', '{bad']) assert.throws(() => rt.parsePayload(bad), (e) => e.code === 3);
  assert.throws(() => rt.parsePayload('{"a":"' + 'x'.repeat(9000) + '"}'), (e) => e.code === 3);
});
