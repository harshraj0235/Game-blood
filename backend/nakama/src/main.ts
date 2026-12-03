function InitModule(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, initializer: nkruntime.Initializer) {
  nk.leaderboardCreate(LEADERBOARD_WEEKLY, true, nkruntime.SortOrder.DESCENDING, nkruntime.Operator.INCREMENTAL, LEADERBOARD_WEEKLY_RESET, { name: 'Weekly fame' }, true);

  initializer.registerBeforeAuthenticateDevice(beforeAuthenticateDevice);
  initializer.registerAfterAuthenticateDevice(afterAuthenticateDevice);
  initializer.registerRtBefore('ChannelJoin', beforeChannelJoin);
  initializer.registerRtBefore('MatchmakerAdd', beforeMatchmakerAdd);
  initializer.registerMatchmakerMatched(matchmakerMatched);

  initializer.registerRpc(RPC.profileGet, rpcProfileGet);
  initializer.registerRpc(RPC.profileSetName, rpcProfileSetName);
  initializer.registerRpc(RPC.onboardingComplete, rpcOnboardingComplete);
  initializer.registerRpc(RPC.tutorialComplete, rpcTutorialComplete);
  initializer.registerRpc(RPC.privacySetConsent, rpcPrivacySetConsent);
  initializer.registerRpc(RPC.accountDelete, rpcAccountDelete);
  initializer.registerRpc(RPC.catalogList, rpcCatalogList);
  initializer.registerRpc(RPC.cosmeticPurchase, rpcCosmeticPurchase);
  initializer.registerRpc(RPC.cosmeticEquip, rpcCosmeticEquip);
  initializer.registerRpc(RPC.leaderboardGet, rpcLeaderboardGet);
  initializer.registerRpc(RPC.roomCreate, rpcRoomCreate);
  initializer.registerRpc(RPC.roomJoin, rpcRoomJoin);
  initializer.registerRpc(RPC.roomLeave, rpcRoomLeave);
  initializer.registerRpc(RPC.roomStart, rpcRoomStart);
  initializer.registerRpc(RPC.matchPractice, rpcMatchPractice);
  initializer.registerRpc(RPC.matchActive, rpcMatchActive);
  initializer.registerRpc(RPC.matchResultSubmit, rpcMatchResultSubmit);
  initializer.registerRpc(RPC.reportPlayer, rpcReportPlayer);
  initializer.registerRpc(RPC.blockPlayer, rpcBlockPlayer);
  initializer.registerRpc(RPC.unblockPlayer, rpcUnblockPlayer);
  initializer.registerRpc(RPC.blockedList, rpcBlockedList);
  initializer.registerRpc(RPC.analyticsTrack, rpcAnalyticsTrack);

  logger.info('Last Bench Legends runtime loaded (%s)', env(ctx, 'LBL_ENVIRONMENT') || 'unknown');
}
