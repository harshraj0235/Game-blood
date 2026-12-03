interface ProfileState {
  xp: number;
  wins: number;
  matches: number;
  tutorialDone: boolean;
  onboardingDone: boolean;
  ageBand: string; // '13-17' | '18+' — only the band is stored, never a birth date
  analyticsConsent: boolean;
  characterId: string;
  equipped: string[];
  coinDay: string;
  coinsToday: number;
  displayNameSet: boolean;
}

function newProfile(): ProfileState {
  return {
    xp: 0, wins: 0, matches: 0, tutorialDone: false, onboardingDone: false, ageBand: '',
    analyticsConsent: false, // privacy by default: opt-in only
    characterId: 'char_tara', equipped: ['hat_paper_crown', 'outfit_uniform_blue', 'emote_wave'],
    coinDay: '', coinsToday: 0, displayNameSet: false,
  };
}

interface Versioned<T> { value: T; version: string }

function readProfile(nk: nkruntime.Nakama, userId: string): Versioned<ProfileState> {
  const objs = nk.storageRead([{ collection: COLLECTION_PROFILE, key: KEY_STATE, userId: userId }]);
  if (!objs.length) return { value: newProfile(), version: '*' };
  const base = newProfile() as any;
  const stored = objs[0].value as any;
  for (const k in stored) if (Object.prototype.hasOwnProperty.call(stored, k)) base[k] = stored[k];
  return { value: base as ProfileState, version: objs[0].version };
}

function profileWrite(userId: string, p: ProfileState, version: string): nkruntime.StorageWriteRequest {
  // Read: owner only. Write: server only — clients can never edit XP, wins or inventory directly.
  return { collection: COLLECTION_PROFILE, key: KEY_STATE, userId: userId, value: p, version: version, permissionRead: 1, permissionWrite: 0 };
}

function readOwned(nk: nkruntime.Nakama, userId: string): Versioned<string[]> {
  const objs = nk.storageRead([{ collection: COLLECTION_INVENTORY, key: KEY_OWNED, userId: userId }]);
  if (!objs.length) return { value: defaultItemIds(), version: '*' };
  return { value: (objs[0].value as any).items || [], version: objs[0].version };
}

function ownedWrite(userId: string, items: string[], version: string): nkruntime.StorageWriteRequest {
  return { collection: COLLECTION_INVENTORY, key: KEY_OWNED, userId: userId, value: { items: items }, version: version, permissionRead: 1, permissionWrite: 0 };
}

/** Owned = purchased/default items + free items unlocked by level. */
function effectiveOwned(owned: string[], level: number): string[] {
  const out = owned.slice();
  for (let i = 0; i < CATALOG.length; i++) {
    const it = CATALOG[i];
    if (indexOfStr(out, it.id) < 0 && isLevelUnlocked(it, level)) out.push(it.id);
  }
  return out;
}

function coinsOf(nk: nkruntime.Nakama, userId: string): number {
  const acc = nk.accountGetId(userId);
  const w = acc.wallet as any;
  return w && typeof w[CURRENCY_COINS] === 'number' ? w[CURRENCY_COINS] : 0;
}

function profileView(nk: nkruntime.Nakama, userId: string) {
  const p = readProfile(nk, userId).value;
  const lv = levelForXp(p.xp);
  const acc = nk.accountGetId(userId);
  return {
    userId: userId,
    displayName: acc.user.displayName || acc.user.username,
    level: lv.level,
    xp: p.xp,
    xpIntoLevel: lv.xpIntoLevel,
    xpForNextLevel: lv.xpForNext,
    coins: coinsOf(nk, userId),
    wins: p.wins,
    matchesPlayed: p.matches,
    characterId: p.characterId,
    equipped: p.equipped,
    owned: effectiveOwned(readOwned(nk, userId).value, lv.level),
    tutorialCompleted: p.tutorialDone,
    onboardingCompleted: p.onboardingDone,
    displayNameSet: p.displayNameSet,
    analyticsConsent: p.analyticsConsent,
  };
}

/** Read-modify-write with optimistic concurrency; retries on version conflicts. */
function updateProfile(nk: nkruntime.Nakama, userId: string, mutate: (p: ProfileState) => void): ProfileState {
  for (let attempt = 0; attempt < 5; attempt++) {
    const cur = readProfile(nk, userId);
    mutate(cur.value);
    try {
      nk.storageWrite([profileWrite(userId, cur.value, cur.version)]);
      return cur.value;
    } catch (e) {
      // version conflict: retry
    }
  }
  return fail(nkruntime.Codes.ABORTED, 'profile busy, retry');
}

function afterAuthenticateDevice(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, data: nkruntime.Session, request: nkruntime.AuthenticateDeviceRequest) {
  if (!data.created || !ctx.userId) return;
  try {
    nk.storageWrite([profileWrite(ctx.userId, newProfile(), '*'), ownedWrite(ctx.userId, defaultItemIds(), '*')]);
  } catch (e) {
    logger.warn('profile init skipped for %s: %s', ctx.userId, String(e));
  }
}

function beforeAuthenticateDevice(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, req: nkruntime.AuthenticateDeviceRequest): nkruntime.AuthenticateDeviceRequest | void {
  const id = req.account && req.account.id;
  if (!id || id.length < 16 || id.length > 128) fail(nkruntime.Codes.INVALID_ARGUMENT, 'invalid device id');
  // Usernames are server-generated; a client cannot claim a chosen (possibly offensive) username at sign-up.
  req.username = '';
  return req;
}

const rpcProfileGet: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  return JSON.stringify(profileView(nk, userId));
};

const rpcProfileSetName: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 512);
  const err = validateDisplayName(req.displayName);
  if (err) fail(nkruntime.Codes.INVALID_ARGUMENT, err);
  if (!rateLimit(nk, userId, 'rename', 5)) fail(nkruntime.Codes.RESOURCE_EXHAUSTED, 'too many name changes today');
  nk.accountUpdateId(userId, null, req.displayName, null, null, null, null, null);
  updateProfile(nk, userId, function (p) { p.displayNameSet = true; });
  return JSON.stringify(profileView(nk, userId));
};

const rpcOnboardingComplete: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 512);
  // Under-13s are stopped in the client before any account exists; the server double-checks.
  if (req.ageBand !== '13-17' && req.ageBand !== '18+') fail(nkruntime.Codes.INVALID_ARGUMENT, 'unsupported age band');
  updateProfile(nk, userId, function (p) {
    p.onboardingDone = true;
    p.ageBand = req.ageBand;
    // Teens can never be opted in to analytics here; adults choose explicitly.
    p.analyticsConsent = req.ageBand === '18+' && req.analyticsConsent === true;
  });
  return JSON.stringify(profileView(nk, userId));
};

const rpcTutorialComplete: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  updateProfile(nk, userId, function (p) { p.tutorialDone = true; });
  return JSON.stringify(profileView(nk, userId));
};

const rpcPrivacySetConsent: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 256);
  if (typeof req.analytics !== 'boolean') fail(nkruntime.Codes.INVALID_ARGUMENT, 'analytics must be boolean');
  updateProfile(nk, userId, function (p) {
    if (req.analytics && p.ageBand !== '18+') fail(nkruntime.Codes.FAILED_PRECONDITION, 'analytics consent requires 18+');
    p.analyticsConsent = req.analytics;
  });
  return JSON.stringify(profileView(nk, userId));
};

const rpcAccountDelete: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 256);
  if (req.confirm !== 'DELETE') fail(nkruntime.Codes.INVALID_ARGUMENT, 'confirm must be "DELETE"');
  nk.accountDeleteId(userId, false);
  logger.info('account deleted on request');
  return JSON.stringify({ deleted: true });
};
