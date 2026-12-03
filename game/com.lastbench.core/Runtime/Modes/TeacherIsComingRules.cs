using System.Collections.Generic;
using LastBench.Core.Config;
using LastBench.Core.Determinism;
using LastBench.Core.Geometry;

namespace LastBench.Core.Modes
{
    public enum TeacherPhase { Calm = 0, Warning = 1, Watching = 2 }

    /// <summary>
    /// Sneak through the corridor collecting homework pages, then reach the exit. The teacher cycles
    /// Calm -> Warning (footsteps cue) -> Watching. Anyone visible and still moving once the watch grace
    /// expires is caught and sent back to the start (pages are kept, so being caught never wipes a run).
    /// Phase timings come from a seeded RNG, so the server and replays agree; clients only receive the phase.
    /// </summary>
    public sealed class TeacherIsComingRules : GameModeBase
    {
        private readonly TeacherIsComingConfig _cfg;
        private DeterministicRandom _rng;
        private TeacherPhase _phase;
        private int _phaseEndTick;
        private int _watchStartTick;
        private readonly Dictionary<string, HashSet<int>> _pages = new Dictionary<string, HashSet<int>>();
        private readonly Dictionary<string, int> _caughtCount = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _finishTick = new Dictionary<string, int>();
        private readonly List<string> _finishOrder = new List<string>();
        private int _firstFinishTick = -1;
        private Hints _hints;

        public TeacherIsComingRules(TeacherIsComingConfig cfg) { _cfg = cfg; }

        public override string ModeId => ModeIds.TeacherIsComing;
        public override IBotHints BotHints => _hints;
        public TeacherPhase Phase => _phase;
        public int CaughtCount(string playerId) => _caughtCount[playerId];
        public int PagesCollected(string playerId) => _pages[playerId].Count;
        public bool HasFinished(string playerId) => _finishTick.ContainsKey(playerId);

        private int PagesNeeded => System.Math.Min(_cfg.PagesRequired, Ctx.Layout.PageZones.Count);

        public override void Begin(RoundContext context)
        {
            base.Begin(context);
            _rng = new DeterministicRandom(DeterministicRandom.Derive(context.Seed, 0x7EAC4E5));
            _pages.Clear(); _caughtCount.Clear(); _finishTick.Clear(); _finishOrder.Clear();
            _firstFinishTick = -1;
            foreach (var p in context.Participants) { _pages[p] = new HashSet<int>(); _caughtCount[p] = 0; }
            _hints = new Hints(this);
            EnterPhase(TeacherPhase.Calm, context.StartTick);
        }

        private void EnterPhase(TeacherPhase phase, int tick)
        {
            _phase = phase;
            float seconds;
            switch (phase)
            {
                case TeacherPhase.Calm: seconds = _rng.Range(_cfg.CalmMinSeconds, _cfg.CalmMaxSeconds); break;
                case TeacherPhase.Warning: seconds = _cfg.WarningSeconds; break;
                default: seconds = _cfg.WatchingSeconds; _watchStartTick = tick; break;
            }
            _phaseEndTick = tick + Ctx.Clock.SecondsToTicks(seconds);
            Emit(ModeEventType.TeacherPhaseChanged, null, (int)phase);
        }

        public bool IsHidden(Vec3 pos)
        {
            foreach (var h in Ctx.Layout.HideZones) if (h.Contains(pos)) return true;
            return false;
        }

        protected override void OnTick(int tick)
        {
            if (tick >= _phaseEndTick)
            {
                var next = _phase == TeacherPhase.Calm ? TeacherPhase.Warning
                         : _phase == TeacherPhase.Warning ? TeacherPhase.Watching : TeacherPhase.Calm;
                EnterPhase(next, tick);
            }

            bool enforcing = _phase == TeacherPhase.Watching &&
                             tick - _watchStartTick >= Ctx.Clock.SecondsToTicks(_cfg.WatchGraceSeconds);
            var layout = Ctx.Layout;

            for (int i = 0; i < Ctx.Participants.Count; i++)
            {
                var p = Ctx.Participants[i];
                if (_finishTick.ContainsKey(p)) continue;
                var pos = Ctx.World.GetPosition(p);

                if (pos.Y < layout.KillPlaneY || !pos.IsFinite)
                {
                    Ctx.World.Teleport(p, SpawnFor(i));
                    Emit(ModeEventType.Respawned, p, 0);
                    continue;
                }

                if (enforcing && !IsHidden(pos) && Ctx.World.GetVelocity(p).HorizontalMagnitude > _cfg.CaughtSpeedThreshold)
                {
                    _caughtCount[p]++;
                    Ctx.World.Teleport(p, SpawnFor(i));
                    Emit(ModeEventType.Caught, p, _caughtCount[p]);
                    continue;
                }

                var pages = _pages[p];
                for (int z = 0; z < layout.PageZones.Count; z++)
                {
                    if (!pages.Contains(z) && layout.PageZones[z].Contains(pos))
                    {
                        pages.Add(z);
                        Emit(ModeEventType.PageCollected, p, pages.Count);
                    }
                }

                if (pages.Count >= PagesNeeded && layout.Exit.Contains(pos))
                {
                    _finishTick[p] = tick;
                    _finishOrder.Add(p);
                    if (_firstFinishTick < 0) _firstFinishTick = tick;
                    Emit(ModeEventType.Finished, p, _finishOrder.Count);
                }
            }

            int needed = CeilFraction(Ctx.Participants.Count, _cfg.FinishFractionToEnd);
            bool timeUp = ElapsedTicks >= Ctx.Clock.SecondsToTicks(_cfg.TimeLimitSeconds);
            bool afterFirst = _firstFinishTick >= 0 && tick - _firstFinishTick >= Ctx.Clock.SecondsToTicks(_cfg.AfterFirstFinishSeconds);
            if (_finishOrder.Count >= needed || timeUp || afterFirst) IsFinished = true;
        }

        public override IReadOnlyList<RoundStanding> GetStandings()
        {
            var list = new List<RoundStanding>();
            foreach (var p in _finishOrder) list.Add(new RoundStanding { PlayerId = p, Completed = true, Progress = 2f });
            var rest = new List<RoundStanding>();
            foreach (var p in Ctx.Participants)
            {
                if (_finishTick.ContainsKey(p)) continue;
                float pageScore = PagesNeeded == 0 ? 1f : _pages[p].Count / (float)PagesNeeded;
                float closeness = 1f / (1f + Vec3.HorizontalDistance(Ctx.World.GetPosition(p), Ctx.Layout.Exit.Center));
                rest.Add(new RoundStanding { PlayerId = p, Completed = false, Progress = pageScore + closeness * 0.5f });
            }
            rest.Sort((a, b) =>
            {
                int c = b.Progress.CompareTo(a.Progress);
                if (c != 0) return c;
                c = _caughtCount[a.PlayerId].CompareTo(_caughtCount[b.PlayerId]);
                return c != 0 ? c : string.CompareOrdinal(a.PlayerId, b.PlayerId);
            });
            list.AddRange(rest);
            return AssignPlacements(list, (a, b) => !a.Completed && !b.Completed && a.Progress == b.Progress &&
                                                     _caughtCount[a.PlayerId] == _caughtCount[b.PlayerId]);
        }

        private sealed class Hints : IBotHints
        {
            private readonly TeacherIsComingRules _r;
            public Hints(TeacherIsComingRules r) { _r = r; }

            public bool TryGetTarget(string playerId, Vec3 position, out Vec3 target)
            {
                target = position;
                if (_r.HasFinished(playerId)) return false;
                var layout = _r.Ctx.Layout;
                var pages = _r._pages[playerId];
                if (pages.Count < _r.PagesNeeded)
                {
                    float best = float.MaxValue;
                    for (int z = 0; z < layout.PageZones.Count; z++)
                    {
                        if (pages.Contains(z)) continue;
                        float d = Vec3.HorizontalDistance(position, layout.PageZones[z].Center);
                        if (d < best) { best = d; target = layout.PageZones[z].Center; }
                    }
                    return true;
                }
                target = layout.Exit.Center;
                return true;
            }

            public bool ShouldHoldStill(string playerId, Vec3 position) =>
                _r._phase != TeacherPhase.Calm && !_r.IsHidden(position);


            public bool ShouldJump(string playerId, Vec3 position) => false;
        }
    }
}
