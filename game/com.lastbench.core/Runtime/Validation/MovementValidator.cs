using System.Collections.Generic;
using LastBench.Core.Config;
using LastBench.Core.Geometry;

namespace LastBench.Core.Validation
{
    public enum MovementViolation { None, NonFinite, HorizontalSpeed, VerticalRise }

    /// <summary>
    /// Server-side sanity check on authoritative positions, tick to tick. With server authority a client cannot
    /// move its body directly, so a violation means a physics exploit (e.g. clipping launch), a bug in a hazard,
    /// or a compromised server build. The host corrects the body (rewinds to the last good position) and the
    /// <see cref="AntiCheatLedger"/> counts strikes for review. Teleports issued by the rules are exempted by
    /// calling <see cref="Reset"/>.
    /// </summary>
    public sealed class MovementValidator
    {
        private readonly MovementConfig _cfg;
        private readonly float _tolerance;
        private readonly Dictionary<string, Vec3> _last = new Dictionary<string, Vec3>();

        /// <param name="externalSpeedAllowance">Extra horizontal speed hazards may impart (bumpers, conveyors).</param>
        public MovementValidator(MovementConfig cfg, float externalSpeedAllowance = 6f, float tolerance = 1.15f)
        {
            _cfg = cfg;
            ExternalSpeedAllowance = externalSpeedAllowance;
            _tolerance = tolerance;
        }

        public float ExternalSpeedAllowance { get; }

        public void Reset(string playerId, Vec3 position) => _last[playerId] = position;

        public MovementViolation Check(string playerId, Vec3 position, float dt, out Vec3 lastGood)
        {
            if (!_last.TryGetValue(playerId, out lastGood))
            {
                _last[playerId] = position;
                lastGood = position;
                return MovementViolation.None;
            }
            if (!position.IsFinite) return MovementViolation.NonFinite;

            var d = position - lastGood;
            float maxH = (_cfg.TheoreticalMaxHorizontalSpeed + ExternalSpeedAllowance) * dt * _tolerance + 0.01f;
            if (d.HorizontalMagnitude > maxH) return MovementViolation.HorizontalSpeed;
            float maxUp = System.Math.Max(_cfg.JumpVelocity, _cfg.DiveUpVelocity) * dt * _tolerance + 0.05f + ExternalSpeedAllowance * dt;
            if (d.Y > maxUp) return MovementViolation.VerticalRise;

            _last[playerId] = position;
            return MovementViolation.None;
        }
    }

    /// <summary>Counts suspicious events per player and match. Flags are sent with the signed match result for review.</summary>
    public sealed class AntiCheatLedger
    {
        private readonly Dictionary<string, int> _strikes = new Dictionary<string, int>();
        public int FlagThreshold { get; }

        public AntiCheatLedger(int flagThreshold = 10) { FlagThreshold = flagThreshold; }

        public void Strike(string playerId)
        {
            _strikes.TryGetValue(playerId, out int n);
            _strikes[playerId] = n + 1;
        }

        public int Strikes(string playerId) => _strikes.TryGetValue(playerId, out int n) ? n : 0;
        public bool IsFlagged(string playerId) => Strikes(playerId) >= FlagThreshold;
    }
}
