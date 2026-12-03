using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace LastBench.Core.Match
{
    public sealed class PlayerMatchResult
    {
        public string PlayerId;
        public bool IsBot;
        public bool Abandoned;
        public int Placement;
        public int TotalPoints;
        public List<int> RoundPlacements = new List<int>();
    }

    /// <summary>
    /// Final result of a match, produced only by the game server. It is serialized to a canonical JSON string,
    /// signed with HMAC-SHA256 (see <see cref="Security.MatchResultSigner"/>) and posted server-to-server to the
    /// backend, which computes XP/coins itself. Clients never submit results, scores or rewards.
    /// </summary>
    public sealed class MatchResult
    {
        public string MatchId;
        public string Region = "";
        public long EndedAtUnix;
        public List<string> Modes = new List<string>();
        public List<PlayerMatchResult> Players = new List<PlayerMatchResult>();

        public PlayerMatchResult Find(string id)
        {
            foreach (var p in Players) if (p.PlayerId == id) return p;
            return null;
        }

        /// <summary>Stable field order and no whitespace, so the signature is reproducible.</summary>
        public string ToCanonicalJson()
        {
            var sb = new StringBuilder(256);
            sb.Append("{\"v\":1,\"matchId\":"); Str(sb, MatchId);
            sb.Append(",\"region\":"); Str(sb, Region);
            sb.Append(",\"endedAt\":").Append(EndedAtUnix.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"modes\":[");
            for (int i = 0; i < Modes.Count; i++) { if (i > 0) sb.Append(','); Str(sb, Modes[i]); }
            sb.Append("],\"players\":[");
            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                if (i > 0) sb.Append(',');
                sb.Append("{\"id\":"); Str(sb, p.PlayerId);
                sb.Append(",\"bot\":").Append(p.IsBot ? "true" : "false");
                sb.Append(",\"abandoned\":").Append(p.Abandoned ? "true" : "false");
                sb.Append(",\"placement\":").Append(p.Placement.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"points\":").Append(p.TotalPoints.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"rounds\":[");
                for (int r = 0; r < p.RoundPlacements.Count; r++)
                {
                    if (r > 0) sb.Append(',');
                    sb.Append(p.RoundPlacements[r].ToString(CultureInfo.InvariantCulture));
                }
                sb.Append("]}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static void Str(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
