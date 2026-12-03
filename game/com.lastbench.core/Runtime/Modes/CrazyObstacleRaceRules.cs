using System.Collections.Generic;
using LastBench.Core.Config;
using LastBench.Core.Determinism;
using LastBench.Core.Geometry;

namespace LastBench.Core.Modes
{
    public enum TileState { Solid = 0, Warning = 1, Dropped = 2 }

    /// <summary>
    /// Survival on a grid of desks/floor tiles over the gym pit. Tiles are warned (shake + colour) and then
    /// drop on a seeded schedule that speeds up with difficulty. Falling below the kill plane eliminates.
    /// Last players standing place highest; players still alive when the round ends share first place.
    /// </summary>
    public sealed class CrazyObstacleRaceRules : GameModeBase
    {
        private readonly CrazyObstacleRaceConfig _cfg;
        private DeterministicRandom _rng;
        private TileState[] _tiles;
        private readonly List<KeyValuePair<int, int>> _pendingDrops = new List<KeyValuePair<int, int>>(); // tile, dropTick
        private readonly Dictionary<string, int> _eliminatedTick = new Dictionary<string, int>();
        private int _nextDropTick;
        private int _difficulty;
        private int _minRemaining;
        private Hints _hints;
        private float _sweeperAngle;
        private float _sweeperPrevAngle;
        private readonly Dictionary<string, int> _sweeperCooldownUntil = new Dictionary<string, int>();

        public CrazyObstacleRaceRules(CrazyObstacleRaceConfig cfg) { _cfg = cfg; }

        public override string ModeId => ModeIds.CrazyObstacleRace;
        public override IBotHints BotHints => _hints;
        public int Difficulty => _difficulty;
        public bool IsEliminated(string playerId) => _eliminatedTick.ContainsKey(playerId);
        public int AliveCount => Ctx.Participants.Count - _eliminatedTick.Count;
        public TileState GetTile(int index) => _tiles[index];
        public int TileCount => _tiles.Length;
        public bool SweeperActive => _difficulty >= _cfg.SweeperFromDifficulty;
        /// <summary>Broom angle in radians, replicated to clients for presentation.</summary>
        public float SweeperAngle => _sweeperAngle;
        private float SweeperSpeed => _cfg.SweeperBaseSpeedRadPerSec + _cfg.SweeperSpeedPerDifficulty * _difficulty;

        private Vec3 ArenaCenter
        {
            get
            {
                var l = Ctx.Layout;
                return new Vec3(l.ArenaOrigin.X + l.ArenaColumns * l.TileSize * 0.5f, l.GroundY, l.ArenaOrigin.Z + l.ArenaRows * l.TileSize * 0.5f);
            }
        }

        private float SweeperLength
        {
            get
            {
                var l = Ctx.Layout;
                float hx = l.ArenaColumns * l.TileSize * 0.5f, hz = l.ArenaRows * l.TileSize * 0.5f;
                return (float)System.Math.Sqrt(hx * hx + hz * hz);
            }
        }

        private static float Wrap(float a)
        {
            const float twoPi = (float)(2 * System.Math.PI);
            a %= twoPi;
            return a < 0 ? a + twoPi : a;
        }

        /// <summary>Angle still to travel before the broom reaches the point (0..2pi).</summary>
        private float AngleUntilSweep(Vec3 p)
        {
            var c = ArenaCenter;
            float pa = (float)System.Math.Atan2(p.Z - c.Z, p.X - c.X);
            return Wrap(pa - _sweeperAngle);
        }

        public override void Begin(RoundContext context)
        {
            var l = context.Layout;
            _tiles = new TileState[l.ArenaColumns * l.ArenaRows];
            _rng = new DeterministicRandom(DeterministicRandom.Derive(context.Seed, 0xC4A2));
            _pendingDrops.Clear(); _eliminatedTick.Clear(); _sweeperCooldownUntil.Clear();
            _sweeperAngle = 0; _sweeperPrevAngle = 0;
            _difficulty = 0;
            // The arena keeps shrinking well below one tile per player: the endgame needs real pressure.
            _minRemaining = System.Math.Max(2, (int)(_tiles.Length * _cfg.MinRemainingTileFraction));
            _minRemaining = System.Math.Min(_minRemaining, _tiles.Length);
            _hints = new Hints(this);
            base.Begin(context);
            _nextDropTick = context.StartTick + context.Clock.SecondsToTicks(_cfg.FirstDropAfterSeconds);
        }

        public int TileIndexAt(Vec3 p)
        {
            var l = Ctx.Layout;
            int c = (int)System.Math.Floor((p.X - l.ArenaOrigin.X) / l.TileSize);
            int r = (int)System.Math.Floor((p.Z - l.ArenaOrigin.Z) / l.TileSize);
            if (c < 0 || r < 0 || c >= l.ArenaColumns || r >= l.ArenaRows) return -1;
            return r * l.ArenaColumns + c;
        }

        public Vec3 TileCenter(int index)
        {
            var l = Ctx.Layout;
            int c = index % l.ArenaColumns, r = index / l.ArenaColumns;
            return new Vec3(l.ArenaOrigin.X + (c + 0.5f) * l.TileSize, l.GroundY, l.ArenaOrigin.Z + (r + 0.5f) * l.TileSize);
        }

        public override float? GroundHeightAt(Vec3 p)
        {
            int i = TileIndexAt(p);
            return i >= 0 && _tiles[i] != TileState.Dropped ? Ctx.Layout.GroundY : (float?)null;
        }

        protected override void OnTick(int tick)
        {
            int newDifficulty = System.Math.Min(_cfg.MaxDifficulty, ElapsedTicks / Ctx.Clock.SecondsToTicks(_cfg.DifficultyStepSeconds));
            if (newDifficulty != _difficulty)
            {
                _difficulty = newDifficulty;
                Emit(ModeEventType.DifficultyIncreased, null, _difficulty);
            }

            for (int i = _pendingDrops.Count - 1; i >= 0; i--)
            {
                if (_pendingDrops[i].Value > tick) continue;
                _tiles[_pendingDrops[i].Key] = TileState.Dropped;
                Emit(ModeEventType.TileDropped, null, _pendingDrops[i].Key);
                _pendingDrops.RemoveAt(i);
            }

            if (tick >= _nextDropTick) ScheduleDrops(tick);
            if (SweeperActive) UpdateSweeper(tick);

            foreach (var p in Ctx.Participants)
            {
                if (_eliminatedTick.ContainsKey(p)) continue;
                var pos = Ctx.World.GetPosition(p);
                if (pos.Y < Ctx.Layout.KillPlaneY || !pos.IsFinite)
                {
                    _eliminatedTick[p] = tick;
                    Emit(ModeEventType.Eliminated, p, AliveCount);
                }
            }

            int survivorsTarget = CeilFraction(Ctx.Participants.Count, _cfg.SurvivorFractionToEnd);
            bool timeUp = ElapsedTicks >= Ctx.Clock.SecondsToTicks(_cfg.TimeLimitSeconds);
            if (AliveCount <= survivorsTarget || timeUp) IsFinished = true;
        }

        private void UpdateSweeper(int tick)
        {
            _sweeperPrevAngle = _sweeperAngle;
            float step = SweeperSpeed * Ctx.Clock.DeltaTime;
            _sweeperAngle = Wrap(_sweeperAngle + step);
            var c = ArenaCenter;
            float len = SweeperLength;
            foreach (var p in Ctx.Participants)
            {
                if (_eliminatedTick.ContainsKey(p)) continue;
                if (_sweeperCooldownUntil.TryGetValue(p, out int until) && tick < until) continue;
                var pos = Ctx.World.GetPosition(p);
                if (pos.Y - Ctx.Layout.GroundY > _cfg.SweeperClearHeight) continue; // jumped over it
                float r = Vec3.HorizontalDistance(pos, c);
                if (r > len || r < 0.3f) continue;
                float pa = Wrap((float)System.Math.Atan2(pos.Z - c.Z, pos.X - c.X));
                if (Wrap(pa - _sweeperPrevAngle) > step) continue; // not inside the arc swept this tick

                // Push along the broom's direction of travel, slightly outward.
                float tx = -(float)System.Math.Sin(_sweeperAngle), tz = (float)System.Math.Cos(_sweeperAngle);
                float ox = (pos.X - c.X) / r, oz = (pos.Z - c.Z) / r;
                var v = new Vec3((tx + 0.4f * ox) * _cfg.SweeperKnockbackSpeed, 3f, (tz + 0.4f * oz) * _cfg.SweeperKnockbackSpeed);
                Ctx.World.Knockback(p, v, _cfg.SweeperStunSeconds);
                _sweeperCooldownUntil[p] = tick + Ctx.Clock.SecondsToTicks(1f);
                Emit(ModeEventType.SweeperHit, p, 0);
            }
        }

        private void ScheduleDrops(int tick)
        {
            int solid = 0;
            var candidates = new List<int>();
            for (int i = 0; i < _tiles.Length; i++)
                if (_tiles[i] == TileState.Solid) { solid++; candidates.Add(i); }

            int count = System.Math.Min(_cfg.TilesPerDropStart + _difficulty, solid - _minRemaining);
            int warnTicks = Ctx.Clock.SecondsToTicks(_cfg.TileWarningSeconds);
            for (int n = 0; n < count && candidates.Count > 0; n++)
            {
                int pick = _rng.Range(0, candidates.Count);
                int tile = candidates[pick];
                candidates.RemoveAt(pick);
                _tiles[tile] = TileState.Warning;
                _pendingDrops.Add(new KeyValuePair<int, int>(tile, tick + warnTicks));
                Emit(ModeEventType.TileWarned, null, tile);
            }

            float t = _cfg.MaxDifficulty == 0 ? 1f : _difficulty / (float)_cfg.MaxDifficulty;
            float interval = _cfg.DropIntervalStartSeconds + (_cfg.DropIntervalMinSeconds - _cfg.DropIntervalStartSeconds) * t;
            _nextDropTick = tick + Ctx.Clock.SecondsToTicks(interval);
        }

        public override IReadOnlyList<RoundStanding> GetStandings()
        {
            var list = new List<RoundStanding>();
            foreach (var p in Ctx.Participants)
            {
                bool alive = !_eliminatedTick.ContainsKey(p);
                int survivedTicks = alive ? int.MaxValue : _eliminatedTick[p] - Ctx.StartTick;
                list.Add(new RoundStanding { PlayerId = p, Completed = alive, Progress = alive ? float.MaxValue : survivedTicks });
            }
            list.Sort((a, b) =>
            {
                int c = b.Progress.CompareTo(a.Progress);
                return c != 0 ? c : string.CompareOrdinal(a.PlayerId, b.PlayerId);
            });
            return AssignPlacements(list, (a, b) => a.Progress == b.Progress);
        }

        private sealed class Hints : IBotHints
        {
            private readonly CrazyObstacleRaceRules _r;
            public Hints(CrazyObstacleRaceRules r) { _r = r; }

            public bool TryGetTarget(string playerId, Vec3 position, out Vec3 target)
            {
                target = position;
                if (_r.IsEliminated(playerId)) return false;
                int here = _r.TileIndexAt(position);
                if (here >= 0 && _r._tiles[here] == TileState.Solid)
                {
                    target = _r.TileCenter(here);
                    return true;
                }
                float best = float.MaxValue;
                bool found = false;
                for (int i = 0; i < _r._tiles.Length; i++)
                {
                    if (_r._tiles[i] != TileState.Solid) continue;
                    var c = _r.TileCenter(i);
                    float d = Vec3.HorizontalDistance(position, c);
                    if (d < best) { best = d; target = c; found = true; }
                }
                return found;
            }

            public bool ShouldHoldStill(string playerId, Vec3 position) => false;

            public bool ShouldJump(string playerId, Vec3 position)
            {
                if (!_r.SweeperActive || _r.IsEliminated(playerId)) return false;
                // Jump when the broom is ~0.25 s away: the arc it covers in that time.
                float lead = _r.SweeperSpeed * 0.25f;
                return _r.AngleUntilSweep(position) < lead;
            }
        }
    }
}
