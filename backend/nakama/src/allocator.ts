// Game-server allocation behind one function so the hosting provider can change without touching callers.
// "static" mode (development/staging smoke tests) hands out one configured server address.
// Production needs a fleet provider integration (see NETWORKING.md); until then allocation fails loudly.

interface ServerAllocation { address: string; port: number; region: string }

function allocateGameServer(ctx: nkruntime.Context, logger: nkruntime.Logger, nk: nkruntime.Nakama, matchId: string): ServerAllocation {
  const mode = env(ctx, 'GAME_SERVER_FLEET_MODE') || 'static';
  if (mode === 'static') {
    const addr = env(ctx, 'GAME_SERVER_STATIC_ADDRESS');
    const parts = addr.split(':');
    const port = parts.length === 2 ? parseInt(parts[1], 10) : NaN;
    if (!parts[0] || !(port > 0 && port < 65536)) fail(nkruntime.Codes.UNAVAILABLE, 'no game server configured');
    return { address: parts[0], port: port, region: env(ctx, 'GAME_SERVER_REGION') || 'dev' };
  }
  logger.error('fleet mode %s not implemented', mode);
  return fail(nkruntime.Codes.UNIMPLEMENTED, 'game server fleet not available');
}
