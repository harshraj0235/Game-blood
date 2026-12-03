interface Room {
  code: string;
  hostId: string;
  members: string[];
  createdAt: number;
  status: string; // 'open' | 'started'
  matchId: string;
}

function generateRoomCode(nk: nkruntime.Nakama): string {
  // uuidv4 is generated from a cryptographic RNG on the server; use its hex digits as entropy.
  const hex = nk.uuidv4().replace(/-/g, '') + nk.uuidv4().replace(/-/g, '');
  let code = '';
  for (let i = 0; code.length < ROOM_CODE_LENGTH; i += 2) {
    const byte = parseInt(hex.substr(i, 2), 16);
    if (byte >= 248) continue; // 248 = 8 * 31: reject to avoid modulo bias
    code += ROOM_CODE_ALPHABET.charAt(byte % ROOM_CODE_ALPHABET.length);
  }
  return code;
}

function normalizeRoomCode(code: any): string {
  if (typeof code !== 'string') fail(nkruntime.Codes.INVALID_ARGUMENT, 'code required');
  const c = code.toUpperCase().replace(/[\s-]/g, '');
  if (c.length !== ROOM_CODE_LENGTH) fail(nkruntime.Codes.INVALID_ARGUMENT, 'invalid code');
  for (let i = 0; i < c.length; i++) if (ROOM_CODE_ALPHABET.indexOf(c.charAt(i)) < 0) fail(nkruntime.Codes.INVALID_ARGUMENT, 'invalid code');
  return c;
}

function readRoom(nk: nkruntime.Nakama, code: string): Versioned<Room> | null {
  const objs = nk.storageRead([{ collection: COLLECTION_ROOMS, key: code, userId: SYSTEM_USER_ID }]);
  if (!objs.length) return null;
  const room = objs[0].value as Room;
  if (room.createdAt + ROOM_TTL_SEC < nowSec()) return null;
  return { value: room, version: objs[0].version };
}

function roomWrite(room: Room, version: string): nkruntime.StorageWriteRequest {
  return { collection: COLLECTION_ROOMS, key: room.code, userId: SYSTEM_USER_ID, value: room, version: version, permissionRead: 0, permissionWrite: 0 };
}

function roomView(room: Room) {
  return { code: room.code, hostUserId: room.hostId, memberIds: room.members, maxPlayers: MAX_PLAYERS, status: room.status };
}

function isBlockedBy(nk: nkruntime.Nakama, ownerId: string, otherId: string): boolean {
  let cursor: string | undefined = undefined;
  for (let page = 0; page < 10; page++) {
    const list = nk.friendsList(ownerId, 100, 3, cursor);
    const friends = list.friends || [];
    for (let i = 0; i < friends.length; i++) { const u = friends[i].user; if (u && u.userId === otherId) return true; }
    if (!list.cursor) break;
    cursor = list.cursor;
  }
  return false;
}

/** Mutates a room with optimistic concurrency. */
function updateRoom(nk: nkruntime.Nakama, code: string, mutate: (r: Room) => void): Room {
  for (let attempt = 0; attempt < 5; attempt++) {
    const cur = readRoom(nk, code);
    if (!cur) return fail(nkruntime.Codes.NOT_FOUND, 'room not found');
    mutate(cur.value);
    try {
      nk.storageWrite([roomWrite(cur.value, cur.version)]);
      return cur.value;
    } catch (e) {
      // conflict: retry
    }
  }
  return fail(nkruntime.Codes.ABORTED, 'room busy, retry');
}

const rpcRoomCreate: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  if (!rateLimit(nk, userId, 'room_create', 50)) fail(nkruntime.Codes.RESOURCE_EXHAUSTED, 'too many rooms today');
  for (let attempt = 0; attempt < 5; attempt++) {
    const room: Room = { code: generateRoomCode(nk), hostId: userId, members: [userId], createdAt: nowSec(), status: 'open', matchId: '' };
    const raw = nk.storageRead([{ collection: COLLECTION_ROOMS, key: room.code, userId: SYSTEM_USER_ID }]);
    if (raw.length && readRoom(nk, room.code)) continue; // code in use by a live room
    try {
      // Version '*' = create only; an expired room with the same code is replaced using its version.
      nk.storageWrite([roomWrite(room, raw.length ? raw[0].version : '*')]);
      return JSON.stringify(roomView(room));
    } catch (e) {
      // Code collision; try another.
    }
  }
  return fail(nkruntime.Codes.UNAVAILABLE, 'could not allocate a room code');
};

const rpcRoomJoin: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const code = normalizeRoomCode(parsePayload(payload, 256).code);
  // Rate-limit code guessing.
  if (!rateLimit(nk, userId, 'room_join', 60)) fail(nkruntime.Codes.RESOURCE_EXHAUSTED, 'too many attempts today');
  const room = updateRoom(nk, code, function (r) {
    if (r.status !== 'open') fail(nkruntime.Codes.FAILED_PRECONDITION, 'match already started');
    if (indexOfStr(r.members, userId) >= 0) return;
    if (r.members.length >= MAX_PLAYERS) fail(nkruntime.Codes.RESOURCE_EXHAUSTED, 'room is full');
    if (isBlockedBy(nk, r.hostId, userId)) fail(nkruntime.Codes.NOT_FOUND, 'room not found');
    r.members.push(userId);
  });
  return JSON.stringify(roomView(room));
};

const rpcRoomLeave: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const code = normalizeRoomCode(parsePayload(payload, 256).code);
  const room = updateRoom(nk, code, function (r) {
    const i = indexOfStr(r.members, userId);
    if (i < 0) fail(nkruntime.Codes.NOT_FOUND, 'not in room');
    r.members.splice(i, 1);
    if (r.hostId === userId && r.members.length) r.hostId = r.members[0];
  });
  return JSON.stringify(roomView(room));
};

const rpcRoomStart: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const code = normalizeRoomCode(parsePayload(payload, 256).code);
  const room = updateRoom(nk, code, function (r) {
    if (r.hostId !== userId) fail(nkruntime.Codes.PERMISSION_DENIED, 'only the host can start');
    if (r.status !== 'open') fail(nkruntime.Codes.FAILED_PRECONDITION, 'already started');
    r.status = 'started';
  });
  const matchId = assignMatch(ctx, logger, nk, room.members, 'room');
  updateRoom(nk, code, function (r) { r.matchId = matchId; });
  return JSON.stringify(assignmentView(ctx, nk, userId, readAssignment(nk, userId) as Assignment));
};
