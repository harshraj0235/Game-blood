const rpcCatalogList: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  requireUser(ctx);
  return JSON.stringify({ items: CATALOG });
};

const rpcCosmeticPurchase: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 256);
  if (!isString(req.itemId, 1, 64)) fail(nkruntime.Codes.INVALID_ARGUMENT, 'itemId required');
  const item = findCatalogItem(req.itemId);
  if (!item) fail(nkruntime.Codes.NOT_FOUND, 'unknown item');
  const it = item as CatalogItem;
  if (it.priceCoins <= 0) fail(nkruntime.Codes.FAILED_PRECONDITION, 'item is not for sale; it unlocks by level');

  const level = levelForXp(readProfile(nk, userId).value.xp).level;
  if (level < it.unlockLevel) fail(nkruntime.Codes.FAILED_PRECONDITION, 'requires level ' + it.unlockLevel);

  for (let attempt = 0; attempt < 5; attempt++) {
    const owned = readOwned(nk, userId);
    if (indexOfStr(owned.value, it.id) >= 0) fail(nkruntime.Codes.ALREADY_EXISTS, 'already owned');
    if (coinsOf(nk, userId) < it.priceCoins) fail(nkruntime.Codes.FAILED_PRECONDITION, 'not enough coins');
    const items = owned.value.concat([it.id]);
    try {
      // Atomic: the inventory write (guarded by its version) and the wallet debit commit together or not at all.
      nk.multiUpdate(null, [ownedWrite(userId, items, owned.version)], null,
        [{ userId: userId, changeset: { coins: -it.priceCoins }, metadata: { reason: 'purchase', itemId: it.id } }], true);
      return JSON.stringify({ success: true, itemId: it.id, coins: coinsOf(nk, userId) });
    } catch (e) {
      // Either a concurrent purchase changed the inventory version or the wallet would go negative: re-check.
    }
  }
  return fail(nkruntime.Codes.ABORTED, 'purchase failed, retry');
};

const rpcCosmeticEquip: nkruntime.RpcFunction = function (ctx, logger, nk, payload) {
  const userId = requireUser(ctx);
  const req = parsePayload(payload, 1024);
  if (!Array.isArray(req.itemIds) || req.itemIds.length > 6) fail(nkruntime.Codes.INVALID_ARGUMENT, 'itemIds must be a list of up to 6');
  const p = readProfile(nk, userId).value;
  const owned = effectiveOwned(readOwned(nk, userId).value, levelForXp(p.xp).level);
  const usedSlots: string[] = [];
  let character = '';
  const equipped: string[] = [];
  for (let i = 0; i < req.itemIds.length; i++) {
    const id = req.itemIds[i];
    const item = typeof id === 'string' ? findCatalogItem(id) : null;
    if (!item) fail(nkruntime.Codes.NOT_FOUND, 'unknown item');
    const it = item as CatalogItem;
    if (indexOfStr(owned, it.id) < 0) fail(nkruntime.Codes.PERMISSION_DENIED, 'item not owned: ' + it.id);
    if (indexOfStr(usedSlots, it.slot) >= 0) fail(nkruntime.Codes.INVALID_ARGUMENT, 'one item per slot');
    usedSlots.push(it.slot);
    if (it.slot === 'character') character = it.id; else equipped.push(it.id);
  }
  updateProfile(nk, userId, function (s) {
    if (character) s.characterId = character;
    s.equipped = equipped;
  });
  return JSON.stringify(profileView(nk, userId));
};
