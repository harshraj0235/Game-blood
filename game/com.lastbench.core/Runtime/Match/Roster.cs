using System;
using System.Collections.Generic;
using LastBench.Core.Bots;
using LastBench.Core.Config;
using LastBench.Core.Determinism;

namespace LastBench.Core.Match
{
    public enum SlotState { Connected, Disconnected, Abandoned }

    public sealed class PlayerSlot
    {
        public string PlayerId;
        public string DisplayName;
        public bool IsBot;
        public SlotState State;
        public int DisconnectedAtTick = -1;
        public BotProfile BotProfile;

        /// <summary>Bots, and humans who are disconnected, are driven by a server bot so the match stays fair.</summary>
        public bool IsAutopiloted => IsBot || State != SlotState.Connected;
    }

    public enum JoinResult { Joined, Reconnected, Full, Duplicate, MatchStarted, GraceExpired, NotInMatch }

    /// <summary>
    /// The authoritative list of match participants. Humans who drop keep their slot for the reconnect grace
    /// window; their character is autopiloted meanwhile. After the window they are marked Abandoned
    /// (they still appear in results, but the backend grants them no rewards).
    /// </summary>
    public sealed class Roster
    {
        private readonly MatchConfig _cfg;
        private readonly TickClock _clock;
        private readonly List<PlayerSlot> _slots = new List<PlayerSlot>();
        private bool _locked;

        public Roster(MatchConfig cfg, TickClock clock)
        {
            _cfg = cfg; _clock = clock;
        }

        public IReadOnlyList<PlayerSlot> Slots => _slots;
        public int Count => _slots.Count;
        public bool IsLocked => _locked;

        public int ConnectedHumans
        {
            get
            {
                int n = 0;
                foreach (var s in _slots) if (!s.IsBot && s.State == SlotState.Connected) n++;
                return n;
            }
        }

        public int HumansNotAbandoned
        {
            get
            {
                int n = 0;
                foreach (var s in _slots) if (!s.IsBot && s.State != SlotState.Abandoned) n++;
                return n;
            }
        }

        public PlayerSlot Find(string playerId)
        {
            foreach (var s in _slots) if (s.PlayerId == playerId) return s;
            return null;
        }

        public JoinResult Join(string playerId, string displayName, int tick)
        {
            if (string.IsNullOrEmpty(playerId)) throw new ArgumentException("playerId required");
            var existing = Find(playerId);
            if (existing != null)
            {
                if (existing.IsBot) return JoinResult.Duplicate;
                if (existing.State == SlotState.Connected) return JoinResult.Duplicate;
                if (existing.State == SlotState.Abandoned) return JoinResult.GraceExpired;
                existing.State = SlotState.Connected;
                existing.DisconnectedAtTick = -1;
                return JoinResult.Reconnected;
            }
            if (_locked) return JoinResult.MatchStarted;
            if (_slots.Count >= _cfg.MaxPlayers) return JoinResult.Full;
            _slots.Add(new PlayerSlot { PlayerId = playerId, DisplayName = displayName ?? "", State = SlotState.Connected });
            return JoinResult.Joined;
        }

        public void Disconnect(string playerId, int tick)
        {
            var s = Find(playerId);
            if (s == null || s.IsBot || s.State != SlotState.Connected) return;
            if (!_locked)
            {
                _slots.Remove(s); // Before the match starts a leaver simply frees the slot.
                return;
            }
            s.State = SlotState.Disconnected;
            s.DisconnectedAtTick = tick;
        }

        /// <summary>Adds bots until <paramref name="target"/> participants. Bot ids are deterministic per match seed.</summary>
        public int FillWithBots(int target, ulong seed)
        {
            target = System.Math.Min(target, _cfg.MaxPlayers);
            var rng = new DeterministicRandom(DeterministicRandom.Derive(seed, 0xB075));
            int added = 0;
            int n = 0;
            while (_slots.Count < target)
            {
                n++;
                float r = rng.NextFloat();
                var profile = r < 0.35f ? BotProfile.Easy() : r < 0.85f ? BotProfile.Normal() : BotProfile.Hard();
                _slots.Add(new PlayerSlot
                {
                    PlayerId = "bot-" + n.ToString("00"),
                    DisplayName = BotNames.Pick(rng),
                    IsBot = true,
                    State = SlotState.Connected,
                    BotProfile = profile,
                });
                added++;
            }
            return added;
        }

        public void Lock() => _locked = true;

        /// <summary>Expires reconnect grace windows. Returns the ids that were abandoned this tick.</summary>
        public List<string> Update(int tick)
        {
            var abandoned = new List<string>();
            int grace = _clock.SecondsToTicks(_cfg.ReconnectGraceSeconds);
            foreach (var s in _slots)
            {
                if (s.State == SlotState.Disconnected && tick - s.DisconnectedAtTick >= grace)
                {
                    s.State = SlotState.Abandoned;
                    abandoned.Add(s.PlayerId);
                }
            }
            return abandoned;
        }

        public List<string> ParticipantIds()
        {
            var ids = new List<string>(_slots.Count);
            foreach (var s in _slots) ids.Add(s.PlayerId);
            return ids;
        }
    }

    /// <summary>Original, school-themed bot nicknames. Kept short to fit the HUD.</summary>
    public static class BotNames
    {
        private static readonly string[] Names =
        {
            "BackbenchBoss", "ChalkDust", "NotebookNinja", "TiffinThief", "BellRinger", "HallPassHero",
            "DoodleKing", "LabCoatLegend", "ProxyPro", "CanteenChamp", "MarginMaster", "ExamEscaper",
            "PencilPilot", "RecessRocket", "StaplerSam", "ScaleSlinger",
        };

        public static string Pick(DeterministicRandom rng) => Names[rng.Range(0, Names.Length)];
    }
}
