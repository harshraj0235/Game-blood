using System;
using LastBench.Core.Determinism;
using LastBench.Core.Input;
using LastBench.Core.Geometry;
using LastBench.Core.Modes;

namespace LastBench.Core.Bots
{
    [Serializable]
    public sealed class BotProfile
    {
        public string Name = "normal";
        public float ReactionSeconds = 0.35f;
        /// <summary>Random steering error in radians.</summary>
        public float SteeringNoise = 0.25f;
        /// <summary>Chance per decision to react late (adds a second reaction delay) — makes bots fallible.</summary>
        public float LateReactionChance = 0.1f;
        public float ArriveRadius = 0.6f;
        /// <summary>Chance to mistime a hazard jump (per hazard pass).</summary>
        public float JumpMissChance = 0.25f;

        public static BotProfile Easy() => new BotProfile { Name = "easy", ReactionSeconds = 0.6f, SteeringNoise = 0.5f, LateReactionChance = 0.25f, JumpMissChance = 0.5f };
        public static BotProfile Normal() => new BotProfile();
        public static BotProfile Hard() => new BotProfile { Name = "hard", ReactionSeconds = 0.25f, SteeringNoise = 0.1f, LateReactionChance = 0.03f, JumpMissChance = 0.08f };
    }

    /// <summary>
    /// Server-side bot. Produces the same <see cref="PlayerInput"/> a human client sends, so bots obey every
    /// movement rule and cooldown. Used to fill matches, to stand in for disconnected players (autopilot) and
    /// to run thousands of automated test matches. Deterministic for a given seed.
    /// </summary>
    public sealed class BotBrain
    {
        private readonly BotProfile _profile;
        private readonly DeterministicRandom _rng;
        private readonly int _tickRate;
        private uint _sequence;
        private bool _holding;
        private bool _pendingHold;
        private int _switchAtTick = -1;
        private Vec3 _lastProgressPos;
        private int _lastProgressTick;
        private float _noiseAngle;
        private int _nextNoiseTick;
        private bool _jumpHeldLastTick;
        private bool _hasTarget;
        private Vec3 _target;
        private Vec3 _pendingTarget;
        private int _targetSwitchTick = -1;
        private bool _hazardWasNear;
        private bool _missThisHazard;

        public BotBrain(ulong seed, BotProfile profile, int tickRate)
        {
            _profile = profile ?? BotProfile.Normal();
            _rng = new DeterministicRandom(seed);
            _tickRate = tickRate;
        }

        public BotProfile Profile => _profile;

        /// <summary>Clears per-round memory (targets, pending reactions). Call when a new round begins.</summary>
        public void ResetForNewRound()
        {
            _holding = false; _pendingHold = false; _switchAtTick = -1;
            _hasTarget = false; _targetSwitchTick = -1;
            _jumpHeldLastTick = false;
            _hazardWasNear = false; _missThisHazard = false;
            _lastProgressTick = 0; _lastProgressPos = default;
        }

        /// <param name="hasGroundAt">Probe for floor at a point; on the server this is a physics raycast.</param>
        public PlayerInput Think(string playerId, int tick, Vec3 position, IBotHints hints, Func<Vec3, bool> hasGroundAt)
        {
            _sequence++;
            if (hints == null) return PlayerInput.FromAxes(_sequence, 0, 0);

            // Delayed reaction to "stand still" signals (teacher watching): humans need time too.
            bool wantHold = hints.ShouldHoldStill(playerId, position);
            if (wantHold != _pendingHold)
            {
                _pendingHold = wantHold;
                float delay = _profile.ReactionSeconds * (_rng.Chance(_profile.LateReactionChance) ? 2.5f : 1f);
                _switchAtTick = tick + (int)(delay * _tickRate);
            }
            if (_switchAtTick >= 0 && tick >= _switchAtTick)
            {
                _holding = _pendingHold;
                _switchAtTick = -1;
            }
            if (_holding) return PlayerInput.FromAxes(_sequence, 0, 0);

            if (!hints.TryGetTarget(playerId, position, out var wanted)) return PlayerInput.FromAxes(_sequence, 0, 0);

            // Bots notice a changed goal (e.g. their tile starts shaking) only after their reaction time.
            if (!_hasTarget || Vec3.HorizontalDistance(wanted, _pendingTarget) > 0.5f)
            {
                if (!_hasTarget) { _target = wanted; _hasTarget = true; }
                _pendingTarget = wanted;
                float delay = _profile.ReactionSeconds * (_rng.Chance(_profile.LateReactionChance) ? 2.5f : 1f);
                _targetSwitchTick = tick + (int)(delay * _tickRate);
            }
            if (_targetSwitchTick >= 0 && tick >= _targetSwitchTick)
            {
                _target = _pendingTarget;
                _targetSwitchTick = -1;
            }
            var target = _target;

            var to = (target - position).Horizontal;
            float dist = to.HorizontalMagnitude;
            if (dist < _profile.ArriveRadius)
            {
                _lastProgressPos = position; _lastProgressTick = tick;
                bool near = hints.ShouldJump(playerId, position);
                if (near && !_hazardWasNear) _missThisHazard = _rng.Chance(_profile.JumpMissChance);
                _hazardWasNear = near;
                var b = near && !_missThisHazard && !_jumpHeldLastTick ? InputButtons.Jump : InputButtons.None;
                _jumpHeldLastTick = b != InputButtons.None;
                return PlayerInput.FromAxes(_sequence, 0, 0, b);
            }

            if (tick >= _nextNoiseTick)
            {
                _noiseAngle = _rng.Range(-_profile.SteeringNoise, _profile.SteeringNoise);
                _nextNoiseTick = tick + _tickRate / 2;
            }
            float cos = (float)System.Math.Cos(_noiseAngle), sin = (float)System.Math.Sin(_noiseAngle);
            float dx = to.X / dist, dz = to.Z / dist;
            float x = dx * cos - dz * sin, z = dx * sin + dz * cos;

            var buttons = InputButtons.None;
            bool hazardNear = hints.ShouldJump(playerId, position);
            if (hazardNear && !_hazardWasNear) _missThisHazard = _rng.Chance(_profile.JumpMissChance);
            _hazardWasNear = hazardNear;
            if (hazardNear && !_missThisHazard) buttons |= InputButtons.Jump;
            // Jump gaps: no floor just ahead but floor further ahead.
            var ahead = position + new Vec3(x, 0, z) * 1.0f;
            var farAhead = position + new Vec3(x, 0, z) * 2.5f;
            if (hasGroundAt != null && !hasGroundAt(ahead) && hasGroundAt(farAhead)) buttons |= InputButtons.Jump;

            // Unstick: little progress for a second -> hop.
            if (Vec3.HorizontalDistance(position, _lastProgressPos) > 0.75f)
            {
                _lastProgressPos = position; _lastProgressTick = tick;
            }
            else if (tick - _lastProgressTick > _tickRate)
            {
                buttons |= InputButtons.Jump;
                _lastProgressTick = tick;
            }

            // Release between jumps so a held button is not treated as a fresh press every tick.
            if ((buttons & InputButtons.Jump) != 0 && _jumpHeldLastTick) buttons &= ~InputButtons.Jump;
            _jumpHeldLastTick = (buttons & InputButtons.Jump) != 0;

            return PlayerInput.FromAxes(_sequence, x, z, buttons);
        }
    }
}
