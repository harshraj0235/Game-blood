using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LastBench.Core.Security
{
    public static class Base64Url
    {
        public static string Encode(byte[] data) =>
            Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public static byte[] Decode(string s)
        {
            string b = s.Replace('-', '+').Replace('_', '/');
            switch (b.Length % 4) { case 2: b += "=="; break; case 3: b += "="; break; case 1: throw new FormatException("bad base64url"); }
            return Convert.FromBase64String(b);
        }
    }

    internal static class Hmac
    {
        public static byte[] Sign(byte[] key, string message)
        {
            using (var h = new HMACSHA256(key)) return h.ComputeHash(Encoding.UTF8.GetBytes(message));
        }

        public static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }

    public struct JoinTicket
    {
        public string MatchId;
        public string UserId;
        public long ExpiresAtUnix;
    }

    public enum TicketError { None, Malformed, BadSignature, Expired, WrongMatch }

    /// <summary>
    /// Short-lived ticket the backend issues when it assigns a player to a game server (matchmaking, private
    /// room start or reconnect). The game server verifies it before accepting a connection, so only players the
    /// backend placed in this match can join. Format: base64url("v1|matchId|userId|exp") + "." + base64url(hmac).
    /// The same format is produced by backend/nakama/src/tickets.ts (cross-checked by a shared test vector).
    /// </summary>
    public static class JoinTicketCodec
    {
        public static string Issue(byte[] key, JoinTicket t)
        {
            if (t.MatchId.IndexOf('|') >= 0 || t.UserId.IndexOf('|') >= 0) throw new ArgumentException("ids must not contain '|'");
            string payload = "v1|" + t.MatchId + "|" + t.UserId + "|" + t.ExpiresAtUnix.ToString(CultureInfo.InvariantCulture);
            return Base64Url.Encode(Encoding.UTF8.GetBytes(payload)) + "." + Base64Url.Encode(Hmac.Sign(key, payload));
        }

        public static TicketError Verify(byte[] key, string token, string expectedMatchId, long nowUnix, out JoinTicket ticket)
        {
            ticket = default;
            if (string.IsNullOrEmpty(token) || token.Length > 1024) return TicketError.Malformed;
            int dot = token.IndexOf('.');
            if (dot <= 0 || dot != token.LastIndexOf('.')) return TicketError.Malformed;
            string payload;
            byte[] sig;
            try
            {
                payload = Encoding.UTF8.GetString(Base64Url.Decode(token.Substring(0, dot)));
                sig = Base64Url.Decode(token.Substring(dot + 1));
            }
            catch (FormatException) { return TicketError.Malformed; }

            if (!Hmac.FixedTimeEquals(Hmac.Sign(key, payload), sig)) return TicketError.BadSignature;
            var parts = payload.Split('|');
            if (parts.Length != 4 || parts[0] != "v1") return TicketError.Malformed;
            if (!long.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long exp)) return TicketError.Malformed;
            ticket = new JoinTicket { MatchId = parts[1], UserId = parts[2], ExpiresAtUnix = exp };
            if (nowUnix > exp) return TicketError.Expired;
            if (ticket.MatchId != expectedMatchId) return TicketError.WrongMatch;
            return TicketError.None;
        }
    }

    /// <summary>Signs the canonical match result JSON for the server-to-server result submission.</summary>
    public static class MatchResultSigner
    {
        public static string Sign(byte[] key, string canonicalJson) => Base64Url.Encode(Hmac.Sign(key, canonicalJson));

        public static bool Verify(byte[] key, string canonicalJson, string signature)
        {
            try { return Hmac.FixedTimeEquals(Hmac.Sign(key, canonicalJson), Base64Url.Decode(signature)); }
            catch (FormatException) { return false; }
        }
    }
}
