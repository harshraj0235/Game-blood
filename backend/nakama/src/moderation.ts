// Safety defaults: no free-text chat (quick-chat/emotes go through the game server), report, block, mute
// (client-side, persisted locally), and moderator review via the Nakama console.

const REPORT_REASONS = ['cheating', 'offensive_name', 'harassment', 'griefing', 'other'];

/** Free-text channels are disabled for everyone. Re-enabling needs moderation tooling first (see SECURITY.md). */
const beforeChannelJoin: nkruntime.RtBeforeHookFunction<nkruntime.EnvelopeChannelJoin> = function (ctx, logger, nk, envelope) {
  return undefined; // returning nothing rejects the request
};

const rpcReportPlayer: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 1024);
  if (!isString(req.userId, 36, 36)) fail(nkruntime.Codes.INVALID_ARGUMENT, 'userId required');
  if (req.userId === userId) fail(nkruntime.Codes.INVALID_ARGUMENT, 'cannot report yourself');
  if (indexOfStr(REPORT_REASONS, req.reason) < 0) fail(nkruntime.Codes.INVALID_ARGUMENT, 'unknown reason');
  if (req.matchId !== undefined && !isString(req.matchId, 0, 64)) fail(nkruntime.Codes.INVALID_ARGUMENT, 'bad matchId');
  if (nk.usersGetId([req.userId]).length === 0) fail(nkruntime.Codes.NOT_FOUND, 'player not found');
  if (!rateLimit(nk, userId, 'report', 20)) fail(nkruntime.Codes.RESOURCE_EXHAUSTED, 'report limit reached for today');
  const reportId = nk.uuidv4();
  // Stored under the system user, invisible to players; moderators review in the console.
  nk.storageWrite([{
    collection: COLLECTION_REPORTS, key: reportId, userId: SYSTEM_USER_ID,
    value: { reporter: userId, reported: req.userId, reason: req.reason, matchId: req.matchId || '', at: nowSec(), status: 'open' },
    permissionRead: 0, permissionWrite: 0,
  }]);
  return JSON.stringify({ reportId: reportId });
};

const rpcBlockPlayer: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 256);
  if (!isString(req.userId, 36, 36) || req.userId === userId) fail(nkruntime.Codes.INVALID_ARGUMENT, 'bad userId');
  nk.friendsBlock(userId, ctx.username || '', [req.userId], []);
  return JSON.stringify({ blocked: req.userId });
};

const rpcUnblockPlayer: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 256);
  if (!isString(req.userId, 36, 36)) fail(nkruntime.Codes.INVALID_ARGUMENT, 'bad userId');
  nk.friendsDelete(userId, ctx.username || '', [req.userId], []);
  return JSON.stringify({ unblocked: req.userId });
};

const rpcBlockedList: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const list = nk.friendsList(userId, 100, 3);
  const ids: string[] = [];
  const friends = list.friends || [];
  for (let i = 0; i < friends.length; i++) { const u = friends[i].user; if (u) ids.push(u.userId); }
  return JSON.stringify({ blocked: ids });
};
