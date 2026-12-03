interface Assignment {
  matchId: string;
  address: string;
  port: number;
  region: string;
  source: string; // 'matchmaker' | 'room' | 'practice'
  expiresAt: number;
  finished: boolean;
}

function assignmentWrite(userId: string, a: Assignment): nkruntime.StorageWriteRequest {
  // Not readable by clients: they fetch it through match_active, which adds a fresh signed ticket.
  return { collection: COLLECTION_ASSIGNMENT, key: KEY_CURRENT, userId: userId, value: a, permissionRead: 0, permissionWrite: 0 };
}

function readAssignment(nk: nkruntime.Nakama, userId: string): Assignment | null {
  const objs = nk.storageRead([{ collection: COLLECTION_ASSIGNMENT, key: KEY_CURRENT, userId: userId }]);
  return objs.length ? (objs[0].value as Assignment) : null;
}

function assignmentView(ctx: nkruntime.Context, nk: nkruntime.Nakama, userId: string, a: Assignment) {
  const exp = nowSec() + TICKET_TTL_SEC;
  return {
    matchId: a.matchId,
    serverAddress: a.address,
    serverPort: a.port,
    joinTicket: issueJoinTicket(nk, requireSecret(ctx, 'JOIN_TICKET_KEY'), a.matchId, userId, exp),
    ticketExpiresAt: exp,
  };
}

/** Allocates a server and assigns every listed user to it, then notifies them. */
function assignMatch(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, userIds: string[], source: string): string {
  const matchId = nk.uuidv4();
  const server = allocateGameServer(ctx, logger, nk, matchId);
  const a: Assignment = {
    matchId: matchId, address: server.address, port: server.port, region: server.region,
    source: source, expiresAt: nowSec() + ASSIGNMENT_TTL_SEC, finished: false,
  };
  const writes: nkruntime.StorageWriteRequest[] = [];
  for (let i = 0; i < userIds.length; i++) writes.push(assignmentWrite(userIds[i], a));
  nk.storageWrite(writes);
  const notes: nkruntime.NotificationRequest[] = [];
  for (let i = 0; i < userIds.length; i++) {
    notes.push({
      userId: userIds[i], subject: 'match_ready', code: source === 'room' ? NOTIFY_ROOM_STARTED : NOTIFY_MATCH_READY,
      content: assignmentView(ctx, nk, userIds[i], a), persistent: false,
    });
  }
  nk.notificationsSend(notes);
  logger.info('match %s assigned (%s, %d players)', matchId, source, userIds.length);
  return matchId;
}

const matchmakerMatched: nkruntime.MatchmakerMatchedFunction = function (ctx, logger, nk, matches) {
  const ids: string[] = [];
  for (let i = 0; i < matches.length && ids.length < MAX_PLAYERS; i++) ids.push(matches[i].presence.userId);
  assignMatch(ctx, logger, nk, ids, 'matchmaker');
  // No Nakama-hosted match: gameplay runs on the dedicated game server named in the assignment.
};

/** Server-side clamp of matchmaker requests: clients cannot pick opponents or create tiny farm lobbies. */
const beforeMatchmakerAdd: nkruntime.RtBeforeHookFunction<nkruntime.EnvelopeMatchmakerAdd> = function (ctx, logger, nk, envelope) {
  const m = envelope.matchmakerAdd;
  m.query = '*';
  m.minCount = Math.max(MIN_MATCHMAKER_COUNT, Math.min(MAX_PLAYERS, m.minCount || MIN_MATCHMAKER_COUNT));
  m.maxCount = MAX_PLAYERS;
  m.countMultiple = 1;
  m.stringProperties = {};
  m.numericProperties = {};
  return envelope;
};

/** Population fallback and tutorial: a match with just this player; the game server fills bots. */
const rpcMatchPractice: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  if (!rateLimit(nk, userId, 'practice', 200)) fail(nkruntime.Codes.RESOURCE_EXHAUSTED, 'try again later');
  assignMatch(ctx, logger, nk, [userId], 'practice');
  return JSON.stringify(assignmentView(ctx, nk, userId, readAssignment(nk, userId) as Assignment));
};

/** Reconnect: returns the player's unfinished match with a fresh ticket, or {} when there is none. */
const rpcMatchActive: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const a = readAssignment(nk, userId);
  if (!a || a.finished || a.expiresAt < nowSec()) return JSON.stringify({});
  return JSON.stringify(assignmentView(ctx, nk, userId, a));
};
