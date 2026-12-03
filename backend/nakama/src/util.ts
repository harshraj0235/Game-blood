function fail(code: nkruntime.Codes, message: string): never {
  const err: nkruntime.Error = { message: message, code: code };
  throw err;
}

function requireUser(ctx: nkruntime.Context): string {
  if (!ctx.userId) fail(nkruntime.Codes.UNAUTHENTICATED, 'authentication required');
  return ctx.userId as string;
}

/** Server-to-server calls use the runtime http_key and carry no user. */
function requireServerCaller(ctx: nkruntime.Context): void {
  if (ctx.userId) fail(nkruntime.Codes.PERMISSION_DENIED, 'server-to-server only');
}

function parsePayload(payload: string, maxBytes?: number): any {
  const limit = maxBytes || 8192;
  if (!payload) return {};
  if (payload.length > limit) fail(nkruntime.Codes.INVALID_ARGUMENT, 'payload too large');
  try {
    const v = JSON.parse(payload);
    if (v === null || typeof v !== 'object' || Array.isArray(v)) fail(nkruntime.Codes.INVALID_ARGUMENT, 'payload must be an object');
    return v;
  } catch (e) {
    if (e && (e as any).code) throw e;
    return fail(nkruntime.Codes.INVALID_ARGUMENT, 'invalid JSON');
  }
}

function nowSec(): number {
  return Math.floor(Date.now() / 1000);
}

function dayKey(unixSec: number): string {
  const d = new Date(unixSec * 1000);
  return d.getUTCFullYear() + '-' + (d.getUTCMonth() + 1) + '-' + d.getUTCDate();
}

function env(ctx: nkruntime.Context, name: string): string {
  const v = ctx.env ? ctx.env[name] : undefined;
  return v === undefined || v === null ? '' : String(v);
}

function requireSecret(ctx: nkruntime.Context, name: string): string {
  const v = env(ctx, name);
  // Refuse to run with a missing or placeholder secret rather than silently accepting forged data.
  if (v.length < 32 || v.indexOf('CHANGE_ME') >= 0) fail(nkruntime.Codes.INTERNAL, 'server misconfigured: ' + name);
  return v;
}

function isString(v: any, min: number, max: number): boolean {
  return typeof v === 'string' && v.length >= min && v.length <= max;
}

function isInt(v: any, min: number, max: number): boolean {
  return typeof v === 'number' && Math.floor(v) === v && v >= min && v <= max;
}

function indexOfStr(list: string[], v: string): number {
  for (let i = 0; i < list.length; i++) if (list[i] === v) return i;
  return -1;
}

/** Constant-time string comparison for signatures. */
function safeEqual(a: string, b: string): boolean {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}

/** Per-user daily counter; returns false once the limit is reached. */
function rateLimit(nk: nkruntime.Nakama, userId: string, action: string, limitPerDay: number): boolean {
  const key = action;
  const today = dayKey(nowSec());
  for (let attempt = 0; attempt < 3; attempt++) {
    const objs = nk.storageRead([{ collection: COLLECTION_RATE_LIMIT, key: key, userId: userId }]);
    const cur = objs.length ? objs[0].value : { day: today, count: 0 };
    const count = cur.day === today ? cur.count : 0;
    if (count >= limitPerDay) return false;
    try {
      nk.storageWrite([{
        collection: COLLECTION_RATE_LIMIT, key: key, userId: userId,
        value: { day: today, count: count + 1 },
        version: objs.length ? objs[0].version : '*',
        permissionRead: 0, permissionWrite: 0,
      }]);
      return true;
    } catch (e) {
      // Version conflict: retry with fresh data.
    }
  }
  return false;
}
