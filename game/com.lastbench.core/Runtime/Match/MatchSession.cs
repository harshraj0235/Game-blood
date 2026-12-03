using System;
using System.Collections.Generic;
using LastBench.Core.Config;
using LastBench.Core.Determinism;
using LastBench.Core.Modes;

namespace LastBench.Core.Match
{
    public enum MatchPhase { WaitingForPlayers, Countdown, RoundActive, RoundResults, MatchResults, Closed }

    /// <summary>
    /// Server-authoritative match flow: lobby -> (countdown -> round -> round results) x N -> match results.
    /// Owns the roster, round rules and scoring. Has no networking or engine code: the host (Unity dedicated
    /// server or the headless simulator) feeds it ticks and implements <see cref="IPlayerWorld"/>.
    /// </summary>
    public sealed class MatchSession
    {
        private readonly GameRulesConfig _rules;
        private readonly Func<string, LevelLayout> _layoutFor;
        private readonly IPlayerWorld _world;
        private readonly List<ModeEvent> _events = new List<ModeEvent>();
        private readonly Dictionary<string, PlayerMatchResult> _scores = new Dictionary<string, PlayerMatchResult>();
        private readonly List<IReadOnlyList<RoundStanding>> _roundHistory = new List<IReadOnlyList<RoundStanding>>();
        private int _phaseEndTick;

        public string MatchId { get; }
        public ulong Seed { get; }
        public TickClock Clock { get; }
        public Roster Roster { get; }
        public MatchPhase Phase { get; private set; } = MatchPhase.WaitingForPlayers;
        public int RoundIndex { get; private set; } = -1;
        public IGameModeRules CurrentRules { get; private set; }
        public MatchResult Result { get; private set; }
        public bool EndedEarly { get; private set; }
        /// <summary>Allow matches with no humans (automated tests, soak tests). Off in production.</summary>
        public bool AllowBotOnlyMatch { get; set; }
        public IReadOnlyList<IReadOnlyList<RoundStanding>> RoundHistory => _roundHistory;
        public int PhaseEndTick => _phaseEndTick;

        public MatchSession(string matchId, ulong seed, GameRulesConfig rules, Func<string, LevelLayout> layoutFor, IPlayerWorld world)
        {
            if (string.IsNullOrEmpty(matchId)) throw new ArgumentException("matchId required");
            var errors = rules.ValidateAll();
            if (!errors.Ok) throw new ArgumentException("Invalid rules config:\n" + errors);
            MatchId = matchId;
            Seed = seed;
            _rules = rules;
            _layoutFor = layoutFor ?? throw new ArgumentNullException(nameof(layoutFor));
            _world = world ?? throw new ArgumentNullException(nameof(world));
            Clock = new TickClock(rules.Match.TickRate);
            Roster = new Roster(rules.Match, Clock);
        }

        /// <summary>Locks the roster, fills empty seats with bots up to <paramref name="fillTo"/> and starts the countdown.</summary>
        public void Start(int tick, int fillTo)
        {
            if (Phase != MatchPhase.WaitingForPlayers) throw new InvalidOperationException("Match already started");
            if (Roster.Count == 0 && !AllowBotOnlyMatch) throw new InvalidOperationException("No players");
            Roster.FillWithBots(System.Math.Max(fillTo, _rules.Match.MinPlayers), Seed);
            Roster.Lock();
            foreach (var s in Roster.Slots)
                _scores[s.PlayerId] = new PlayerMatchResult { PlayerId = s.PlayerId, IsBot = s.IsBot };
            BeginCountdown(tick);
        }

        private void BeginCountdown(int tick)
        {
            RoundIndex++;
            Phase = MatchPhase.Countdown;
            _phaseEndTick = tick + Clock.SecondsToTicks(_rules.Match.CountdownSeconds);
            var modeId = _rules.Match.RoundModes[RoundIndex];
            CurrentRules = _rules.CreateRules(modeId);
            var layout = _layoutFor(modeId);
            var layoutErrors = layout.ValidateFor(modeId, Roster.Count);
            if (!layoutErrors.Ok) throw new InvalidOperationException("Invalid layout for " + modeId + ":\n" + layoutErrors);
            // Players are placed on spawns during the countdown so the start is fair for everyone.
            CurrentRules.Begin(new RoundContext
            {
                Clock = Clock,
                Seed = DeterministicRandom.Derive(Seed, (ulong)RoundIndex + 1),
                Participants = Roster.ParticipantIds(),
                Layout = layout,
                World = _world,
                StartTick = _phaseEndTick,
            });
            CurrentRules.DrainEvents();
        }

        /// <summary>True while players may move. During the countdown inputs are ignored (everyone frozen on spawn).</summary>
        public bool AcceptsMovement => Phase == MatchPhase.RoundActive;

        public void Tick(int tick)
        {
            if (Phase == MatchPhase.WaitingForPlayers || Phase == MatchPhase.Closed || Phase == MatchPhase.MatchResults) return;

            Roster.Update(tick);
            if (Roster.HumansNotAbandoned == 0 && !AllowBotOnlyMatch)
            {
                EndedEarly = true;
                if (Phase == MatchPhase.RoundActive) CloseRound(tick);
                FinishMatch();
                return;
            }

            switch (Phase)
            {
                case MatchPhase.Countdown:
                    if (tick >= _phaseEndTick) Phase = MatchPhase.RoundActive;
                    break;
                case MatchPhase.RoundActive:
                    CurrentRules.Tick(tick);
                    _events.AddRange(CurrentRules.DrainEvents());
                    if (CurrentRules.IsFinished)
                    {
                        CloseRound(tick);
                        Phase = MatchPhase.RoundResults;
                        _phaseEndTick = tick + Clock.SecondsToTicks(_rules.Match.RoundResultsSeconds);
                    }
                    break;
                case MatchPhase.RoundResults:
                    if (tick >= _phaseEndTick)
                    {
                        if (RoundIndex + 1 < _rules.Match.RoundModes.Count) BeginCountdown(tick);
                        else FinishMatch();
                    }
                    break;
            }
        }

        private void CloseRound(int tick)
        {
            var standings = CurrentRules.GetStandings();
            _roundHistory.Add(standings);
            foreach (var s in standings)
            {
                var r = _scores[s.PlayerId];
                r.RoundPlacements.Add(s.Placement);
                r.TotalPoints += _rules.Match.PointsFor(s.Placement);
            }
        }

        private void FinishMatch()
        {
            var list = new List<PlayerMatchResult>(_scores.Values);
            foreach (var p in list)
            {
                var slot = Roster.Find(p.PlayerId);
                p.Abandoned = slot != null && !slot.IsBot && slot.State != SlotState.Connected;
            }
            list.Sort((a, b) =>
            {
                int c = CompareFinal(a, b);
                return c != 0 ? c : string.CompareOrdinal(a.PlayerId, b.PlayerId);
            });
            for (int i = 0; i < list.Count; i++)
                list[i].Placement = i > 0 && CompareFinal(list[i - 1], list[i]) == 0 ? list[i - 1].Placement : i + 1;

            var modes = new List<string>();
            for (int i = 0; i < _roundHistory.Count; i++) modes.Add(_rules.Match.RoundModes[i]);
            Result = new MatchResult { MatchId = MatchId, Modes = modes, Players = list };
            Phase = MatchPhase.MatchResults;
        }

        private static int CompareFinal(PlayerMatchResult a, PlayerMatchResult b)
        {
            int c = b.TotalPoints.CompareTo(a.TotalPoints);
            if (c != 0) return c;
            return Sum(a.RoundPlacements).CompareTo(Sum(b.RoundPlacements));
        }

        private static int Sum(List<int> xs) { int s = 0; foreach (var x in xs) s += x; return s; }

        public void Close() => Phase = MatchPhase.Closed;

        public List<ModeEvent> DrainEvents()
        {
            var copy = new List<ModeEvent>(_events);
            _events.Clear();
            return copy;
        }
    }
}
