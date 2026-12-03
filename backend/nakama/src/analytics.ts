// Consent-gated, allowlisted analytics. No free text, no device identifiers, pseudonymous user hash only.
// Events are emitted as structured log lines for the log pipeline to forward (see BACKEND.md).

const ANALYTICS_EVENTS = [
  'tutorial_started', 'tutorial_completed', 'matchmaking_started', 'matchmaking_cancelled', 'match_started',
  'match_completed', 'match_abandoned', 'reconnect_attempt', 'reconnect_succeeded', 'private_room_created',
  'private_room_joined', 'cosmetic_purchased', 'player_reported', 'settings_changed',
];
const ANALYTICS_PROP_KEYS = ['mode', 'placement', 'duration_s', 'reason', 'slot', 'item', 'setting', 'value', 'device_tier', 'ping_ms'];

const rpcAnalyticsTrack: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 8192);
  if (!Array.isArray(req.events) || req.events.length > 20) fail(nkruntime.Codes.INVALID_ARGUMENT, 'events must be a list of up to 20');
  if (!readProfile(nk, userId).value.analyticsConsent) return JSON.stringify({ accepted: 0, reason: 'no_consent' });
  const salt = requireSecret(ctx, 'ANALYTICS_SALT');
  const subject = nk.sha256Hash(salt + userId).substr(0, 16);
  let accepted = 0;
  for (let i = 0; i < req.events.length; i++) {
    const e = req.events[i];
    if (!e || indexOfStr(ANALYTICS_EVENTS, e.name) < 0) continue;
    const props: { [k: string]: string } = {};
    if (e.props && typeof e.props === 'object') {
      for (const k in e.props) {
        if (!Object.prototype.hasOwnProperty.call(e.props, k) || indexOfStr(ANALYTICS_PROP_KEYS, k) < 0) continue;
        const v = e.props[k];
        if ((typeof v === 'string' && v.length <= 32) || typeof v === 'number' || typeof v === 'boolean') props[k] = String(v);
      }
    }
    logger.info('%s', JSON.stringify({ kind: 'analytics', event: e.name, subject: subject, props: props, at: nowSec() }));
    accepted++;
  }
  return JSON.stringify({ accepted: accepted });
};
