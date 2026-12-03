using System.Collections.Generic;
using LastBench.Core.Config;
using LastBench.Core.Geometry;

namespace LastBench.Core.Modes
{
    /// <summary>
    /// Obstacle race out of the classroom. Checkpoints must be touched in order (no shortcut can skip one),
    /// falling below the kill plane respawns at the last checkpoint, and finish order decides placement.
    /// </summary>
    public sealed class EscapeTheClassroomRules : GameModeBase
    {
        private readonly EscapeClassroomConfig _cfg;
        private readonly Dictionary<string, int> _nextCheckpoint = new Dictionary<string, int>();
        private readonly Dictionary<string, int> _finishTick = new Dictionary<string, int>();
        private readonly List<string> _finishOrder = new List<string>();
        private int _firstFinishTick = -1;
        private Hints _hints;

        public EscapeTheClassroomRules(EscapeClassroomConfig cfg) { _cfg = cfg; }

        public override string ModeId => ModeIds.EscapeTheClassroom;
        public override IBotHints BotHints => _hints;

        public override void Begin(RoundContext context)
        {
            base.Begin(context);
            _nextCheckpoint.Clear(); _finishTick.Clear(); _finishOrder.Clear();
            _firstFinishTick = -1;
            foreach (var p in context.Participants) _nextCheckpoint[p] = 0;
            _hints = new Hints(this);
        }

        public bool HasFinished(string playerId) => _finishTick.ContainsKey(playerId);
        public int NextCheckpointIndex(string playerId) => _nextCheckpoint[playerId];

        protected override void OnTick(int tick)
        {
            var layout = Ctx.Layout;
            foreach (var p in Ctx.Participants)
            {
                if (_finishTick.ContainsKey(p)) continue;
                var pos = Ctx.World.GetPosition(p);

                if (pos.Y < layout.KillPlaneY || !pos.IsFinite)
                {
                    Ctx.World.Teleport(p, RespawnPoint(p));
                    Emit(ModeEventType.Respawned, p, _nextCheckpoint[p]);
                    continue;
                }

                int next = _nextCheckpoint[p];
                if (next < layout.Checkpoints.Count)
                {
                    if (layout.Checkpoints[next].Contains(pos))
                    {
                        _nextCheckpoint[p] = next + 1;
                        Emit(ModeEventType.CheckpointReached, p, next);
                    }
                }
                else if (layout.Finish.Contains(pos))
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
            if (_finishOrder.Count >= needed || timeUp || afterFirst || _finishOrder.Count == Ctx.Participants.Count)
                IsFinished = true;
        }

        private Vec3 RespawnPoint(string p)
        {
            int reached = _nextCheckpoint[p] - 1;
            if (reached >= 0)
            {
                var c = Ctx.Layout.Checkpoints[reached].Center;
                return new Vec3(c.X, Ctx.Layout.GroundY, c.Z);
            }
            return SpawnFor(IndexOf(p));
        }

        public override IReadOnlyList<RoundStanding> GetStandings()
        {
            var list = new List<RoundStanding>();
            foreach (var p in _finishOrder)
                list.Add(new RoundStanding { PlayerId = p, Completed = true, Progress = 1f + 1f / (1 + _finishTick[p]) });

            var unfinished = new List<RoundStanding>();
            foreach (var p in Ctx.Participants)
            {
                if (_finishTick.ContainsKey(p)) continue;
                unfinished.Add(new RoundStanding { PlayerId = p, Completed = false, Progress = ProgressOf(p) });
            }
            unfinished.Sort((a, b) =>
            {
                int c = b.Progress.CompareTo(a.Progress);
                return c != 0 ? c : string.CompareOrdinal(a.PlayerId, b.PlayerId);
            });
            list.AddRange(unfinished);
            // Finishers never tie (finish order is strict); unfinished players tie only on identical progress.
            return AssignPlacements(list, (a, b) => !a.Completed && !b.Completed && a.Progress == b.Progress);
        }

        /// <summary>Checkpoints reached plus closeness to the next target, normalised to [0, 1).</summary>
        private float ProgressOf(string p)
        {
            var layout = Ctx.Layout;
            int next = _nextCheckpoint[p];
            int total = layout.Checkpoints.Count + 1;
            var target = next < layout.Checkpoints.Count ? layout.Checkpoints[next].Center : layout.Finish.Center;
            float dist = Vec3.HorizontalDistance(Ctx.World.GetPosition(p), target);
            float closeness = 1f / (1f + dist);
            return (next + closeness * 0.99f) / total;
        }

        private sealed class Hints : IBotHints
        {
            private readonly EscapeTheClassroomRules _r;
            public Hints(EscapeTheClassroomRules r) { _r = r; }

            public bool TryGetTarget(string playerId, Vec3 position, out Vec3 target)
            {
                var layout = _r.Ctx.Layout;
                if (_r.HasFinished(playerId)) { target = position; return false; }
                int next = _r._nextCheckpoint[playerId];
                target = next < layout.Checkpoints.Count ? layout.Checkpoints[next].Center : layout.Finish.Center;
                return true;
            }

            public bool ShouldHoldStill(string playerId, Vec3 position) => false;


            public bool ShouldJump(string playerId, Vec3 position) => false;
        }
    }
}
