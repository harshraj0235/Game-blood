using System;

namespace LastBench.Core.Config
{
    /// <summary>
    /// Character movement tuning. Identical for every character and cosmetic: cosmetics never change these values.
    /// In Unity this is authored inside a MovementConfigAsset ScriptableObject.
    /// </summary>
    [Serializable]
    public sealed class MovementConfig
    {
        public float MaxRunSpeed = 6.5f;
        public float GroundAcceleration = 45f;
        public float GroundDeceleration = 55f;
        public float AirAcceleration = 18f;
        public float JumpVelocity = 7.8f;
        public float Gravity = -24f;
        public float MaxFallSpeed = -30f;
        public float DiveHorizontalSpeed = 9.5f;
        public float DiveUpVelocity = 3.5f;
        public float DiveCooldownSeconds = 1.25f;
        public float DiveRecoverSeconds = 0.6f;
        public float CoyoteTimeSeconds = 0.1f;

        /// <summary>Highest horizontal speed any legal input can produce. Used by the movement validator.</summary>
        public float TheoreticalMaxHorizontalSpeed => System.Math.Max(MaxRunSpeed, DiveHorizontalSpeed);

        public ConfigErrors Validate()
        {
            var e = new ConfigErrors();
            e.Require(MaxRunSpeed > 0 && MaxRunSpeed < 30, "MaxRunSpeed must be in (0, 30)");
            e.Require(GroundAcceleration > 0, "GroundAcceleration must be > 0");
            e.Require(GroundDeceleration > 0, "GroundDeceleration must be > 0");
            e.Require(AirAcceleration >= 0, "AirAcceleration must be >= 0");
            e.Require(JumpVelocity > 0, "JumpVelocity must be > 0");
            e.Require(Gravity < 0, "Gravity must be negative");
            e.Require(MaxFallSpeed < 0, "MaxFallSpeed must be negative");
            e.Require(DiveHorizontalSpeed >= MaxRunSpeed, "DiveHorizontalSpeed must be >= MaxRunSpeed");
            e.Require(DiveCooldownSeconds >= DiveRecoverSeconds, "Dive cooldown must cover the recovery time");
            e.Require(CoyoteTimeSeconds >= 0 && CoyoteTimeSeconds <= 0.3f, "CoyoteTimeSeconds must be in [0, 0.3]");
            return e;
        }
    }
}
