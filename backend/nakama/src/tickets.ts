// Join tickets and result signatures. Format matches game/com.lastbench.core/Runtime/Security/HmacTokens.cs:
// ticket = base64url("v1|matchId|userId|exp") + "." + base64url(HMAC-SHA256(payload, key)), no padding.

function b64url(nk: nkruntime.Nakama, data: string | ArrayBuffer): string {
  return nk.base64UrlEncode(data, false);
}

function hmacB64Url(nk: nkruntime.Nakama, message: string, key: string): string {
  return b64url(nk, nk.hmacSha256Hash(message, key));
}

function issueJoinTicket(nk: nkruntime.Nakama, key: string, matchId: string, userId: string, expiresAtUnix: number): string {
  if (matchId.indexOf('|') >= 0 || userId.indexOf('|') >= 0) fail(nkruntime.Codes.INVALID_ARGUMENT, 'bad id');
  const payload = 'v1|' + matchId + '|' + userId + '|' + Math.floor(expiresAtUnix);
  return b64url(nk, payload) + '.' + hmacB64Url(nk, payload, key);
}

function verifyResultSignature(nk: nkruntime.Nakama, key: string, canonicalJson: string, signature: string): boolean {
  if (typeof signature !== 'string' || signature.length > 128) return false;
  return safeEqual(hmacB64Url(nk, canonicalJson, key), signature);
}
