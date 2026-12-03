using LastBench.Core.Config;
using LastBench.Core.Input;
using LastBench.Core.Geometry;

namespace LastBench.Core.Movement
{
    public struct CharacterState
    {
        public Vec3 Position;
        public Vec3 Velocity;
        public bool Grounded;
        public bool Diving;
        public int TicksSinceGrounded;
        public int DiveCooldownTicks;
        public int RecoverTicks;
        /// <summary>Last jump/dive button state, so holding a button does not repeat the action.</summary>
        public InputButtons PreviousButtons;
    }

    /// <summary>
    /// Pure movement intent model: turns an input into a velocity change. It does not resolve collisions.
    /// In Unity the character motor calls <see cref="ApplyInput"/> each network tick and lets the physics
    /// layer move and collide the body; the headless simulator integrates against simple ground instead.
    /// Running the same function on client (prediction) and server (authority) keeps them in agreement.
    /// </summary>
    public static class MovementModel
    {
        public static void ApplyInput(ref CharacterState s, PlayerInput input, MovementConfig cfg, float dt, int tickRate)
        {
            if (s.DiveCooldownTicks > 0) s.DiveCooldownTicks--;
            if (s.RecoverTicks > 0) s.RecoverTicks--;
            if (s.Grounded) s.TicksSinceGrounded = 0; else s.TicksSinceGrounded++;

            bool pressedJump = input.Has(InputButtons.Jump) && (s.PreviousButtons & InputButtons.Jump) == 0;
            bool pressedDive = input.Has(InputButtons.Dive) && (s.PreviousButtons & InputButtons.Dive) == 0;
            s.PreviousButtons = input.Buttons;

            if (s.Diving && s.Grounded)
            {
                s.Diving = false;
                s.RecoverTicks = (int)(cfg.DiveRecoverSeconds * tickRate);
            }

            float wishX = input.MoveXf, wishZ = input.MoveZf;
            bool canSteer = !s.Diving && s.RecoverTicks == 0;

            if (canSteer)
            {
                float targetX = wishX * cfg.MaxRunSpeed;
                float targetZ = wishZ * cfg.MaxRunSpeed;
                bool hasWish = wishX * wishX + wishZ * wishZ > 1e-4f;
                float accel = s.Grounded ? (hasWish ? cfg.GroundAcceleration : cfg.GroundDeceleration) : cfg.AirAcceleration;
                MoveTowards(ref s.Velocity.X, targetX, accel * dt);
                MoveTowards(ref s.Velocity.Z, targetZ, accel * dt);
            }
            else if (s.RecoverTicks > 0 && s.Grounded)
            {
                MoveTowards(ref s.Velocity.X, 0, cfg.GroundDeceleration * dt);
                MoveTowards(ref s.Velocity.Z, 0, cfg.GroundDeceleration * dt);
            }

            int coyoteTicks = (int)(cfg.CoyoteTimeSeconds * tickRate);
            bool canJump = !s.Diving && s.RecoverTicks == 0 && (s.Grounded || s.TicksSinceGrounded <= coyoteTicks) && s.Velocity.Y <= 0.01f;
            if (pressedJump && canJump)
            {
                s.Velocity.Y = cfg.JumpVelocity;
                s.Grounded = false;
                s.TicksSinceGrounded = coyoteTicks + 1;
            }
            else if (pressedDive && !s.Diving && s.DiveCooldownTicks == 0 && s.RecoverTicks == 0)
            {
                float dirX = wishX, dirZ = wishZ;
                float m = (float)System.Math.Sqrt(dirX * dirX + dirZ * dirZ);
                if (m < 0.1f)
                {
                    dirX = s.Velocity.X; dirZ = s.Velocity.Z;
                    m = (float)System.Math.Sqrt(dirX * dirX + dirZ * dirZ);
                }
                if (m >= 0.1f)
                {
                    s.Velocity.X = dirX / m * cfg.DiveHorizontalSpeed;
                    s.Velocity.Z = dirZ / m * cfg.DiveHorizontalSpeed;
                    s.Velocity.Y = System.Math.Max(s.Velocity.Y, cfg.DiveUpVelocity);
                    s.Diving = true;
                    s.Grounded = false;
                    s.DiveCooldownTicks = (int)(cfg.DiveCooldownSeconds * tickRate);
                }
            }

            if (!s.Grounded)
            {
                s.Velocity.Y += cfg.Gravity * dt;
                if (s.Velocity.Y < cfg.MaxFallSpeed) s.Velocity.Y = cfg.MaxFallSpeed;
            }
        }

        /// <summary>
        /// Integrates position for the headless simulator. <paramref name="groundY"/> is null where there is
        /// no floor (a dropped tile or off the course), which lets the character fall.
        /// </summary>
        public static void Integrate(ref CharacterState s, float dt, float? groundY)
        {
            var next = s.Position + s.Velocity * dt;
            if (groundY.HasValue && s.Velocity.Y <= 0 && next.Y <= groundY.Value && s.Position.Y >= groundY.Value - 0.5f)
            {
                next.Y = groundY.Value;
                s.Velocity.Y = 0;
                s.Grounded = true;
            }
            else
            {
                s.Grounded = false;
            }
            s.Position = next;
        }

        private static void MoveTowards(ref float v, float target, float maxDelta)
        {
            if (v < target) v = System.Math.Min(v + maxDelta, target);
            else if (v > target) v = System.Math.Max(v - maxDelta, target);
        }
    }
}
