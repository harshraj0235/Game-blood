const rpcLeaderboardGet: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 256);
  const limit = isInt(req.limit, 1, 100) ? req.limit : 50;
  let owners: string[] | undefined = undefined;
  if (req.scope === 'friends') {
    owners = [userId];
    const list = nk.friendsList(userId, 100, 0); // state 0 = mutual friends
    const friends = list.friends || [];
    for (let i = 0; i < friends.length; i++) { const u = friends[i].user; if (u) owners.push(u.userId); }
  } else if (req.scope !== undefined && req.scope !== 'global') {
    fail(nkruntime.Codes.INVALID_ARGUMENT, 'scope must be global or friends');
  }
  const res = nk.leaderboardRecordsList(LEADERBOARD_WEEKLY, owners, owners ? 0 : limit);
  const records = owners ? (res.ownerRecords || []) : (res.records || []);
  const out: any[] = [];
  const ids: string[] = [];
  for (let i = 0; i < records.length && i < limit; i++) ids.push(records[i].ownerId);
  const users = ids.length ? nk.usersGetId(ids) : [];
  const names: { [id: string]: string } = {};
  for (let i = 0; i < users.length; i++) names[users[i].userId] = users[i].displayName || users[i].username;
  for (let i = 0; i < records.length && i < limit; i++) {
    const r = records[i];
    out.push({ userId: r.ownerId, displayName: names[r.ownerId] || '', score: r.score, rank: r.rank });
  }
  return JSON.stringify({ scope: owners ? 'friends' : 'global', entries: out });
};
