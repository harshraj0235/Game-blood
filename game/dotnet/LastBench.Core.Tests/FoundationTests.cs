using System;
using System.Linq;
using System.Reflection;
using LastBench.Core.Config;
using LastBench.Core.Determinism;
using LastBench.Core.Geometry;
using LastBench.Core.Input;
using LastBench.Core.Modes;
using LastBench.Core.Movement;
using LastBench.Core.Services;
using LastBench.Core.Simulation;
using Xunit;

namespace LastBench.Core.Tests
{
    public class DeterminismTests
    {
        [Fact]
        public void SameSeedProducesSameSequence()
        {
            var a = new DeterministicRandom(1234);
            var b = new DeterministicRandom(1234);
            for (int i = 0; i < 1000; i++) Assert.Equal(a.NextULong(), b.NextULong());
        }

        [Fact]
        public void SequenceIsPinned()
        {
            // Pinned so a change to the algorithm (which would desync replays and balance data) fails loudly.
            var r = new DeterministicRandom(42);
            Assert.Equal(PinnedFirst, r.NextULong());
        }

        // Cross-checked against an independent Python implementation of SplitMix64 + xorshift64*.
        private const ulong PinnedFirst = 3580622183945639842UL;

        [Fact]
        public void RangesStayInBounds()
        {
            var r = new DeterministicRandom(7);
            for (int i = 0; i < 10000; i++)
            {
                int x = r.Range(-3, 5);
                Assert.InRange(x, -3, 4);
                float f = r.NextFloat();
                Assert.True(f >= 0f && f < 1f);
            }
        }

        [Fact]
        public void TickClockRoundsUp()
        {
            var c = new TickClock(30);
            Assert.Equal(30, c.SecondsToTicks(1f));
            Assert.Equal(11, c.SecondsToTicks(0.35f));
            Assert.Equal(0, c.SecondsToTicks(0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TickClock(1));
        }
    }

    public class ConfigTests
    {
        [Fact]
        public void DefaultsAreValid()
        {
            var errors = new GameRulesConfig().ValidateAll();
            Assert.True(errors.Ok, errors.ToString());
        }

        [Fact]
        public void BadValuesAreReported()
        {
            var m = new MatchConfig { MinPlayers = 13, MaxPlayers = 12, PointsByPlacement = new[] { 1, 5 } };
            m.RoundModes.Add("battle_royale");
            var e = m.Validate();
            Assert.Contains(e.Errors, x => x.Contains("MinPlayers"));
            Assert.Contains(e.Errors, x => x.Contains("non-increasing"));
            Assert.Contains(e.Errors, x => x.Contains("battle_royale"));
            Assert.False(new MovementConfig { Gravity = 5 }.Validate().Ok);
            Assert.False(new TeacherIsComingConfig { WarningSeconds = 0.1f }.Validate().Ok);
        }

        [Theory]
        [InlineData(ModeIds.EscapeTheClassroom)]
        [InlineData(ModeIds.TeacherIsComing)]
        [InlineData(ModeIds.CrazyObstacleRace)]
        public void SchoolMapLayoutsSupportTwelvePlayers(string mode)
        {
            var e = SchoolMapLayouts.For(mode).ValidateFor(mode, 12);
            Assert.True(e.Ok, e.ToString());
        }

        [Fact]
        public void PointsForPlacementClampsToLastValue()
        {
            var m = new MatchConfig();
            Assert.Equal(12, m.PointsFor(1));
            Assert.Equal(1, m.PointsFor(40));
        }

        [Fact]
        public void CosmeticsCarryNoGameplayFields()
        {
            // Guard against pay-to-win creeping in: catalog items may only describe looks, price and unlock level.
            var fields = typeof(CatalogItem).GetFields(BindingFlags.Public | BindingFlags.Instance).Select(f => f.Name).OrderBy(x => x);
            Assert.Equal(new[] { "Id", "IsDefault", "PriceCoins", "Slot", "UnlockLevel" }, fields);
        }
    }

    public class InputTests
    {
        [Fact]
        public void FromAxesClampsAndSanitisesNaN()
        {
            var a = PlayerInput.FromAxes(1, 5f, 5f);
            Assert.True(a.MoveXf * a.MoveXf + a.MoveZf * a.MoveZf <= 1.0001f);
            var b = PlayerInput.FromAxes(2, float.NaN, 1f);
            Assert.Equal(0, b.MoveX);
            Assert.Equal(0, b.MoveZ);
        }

        [Fact]
        public void SanitizerRejectsReplaysAndClampsForgedPackets()
        {
            var s = new InputSanitizer(emoteCooldownTicks: 30);
            var ok = new PlayerInput { Sequence = 5, MoveX = 10 };
            Assert.Equal(InputRejectReason.None, s.Sanitize(ref ok, 0));

            var replay = new PlayerInput { Sequence = 5 };
            Assert.Equal(InputRejectReason.StaleSequence, s.Sanitize(ref replay, 1));

            var forged = new PlayerInput { Sequence = 6, MoveX = 127, MoveZ = 127, Buttons = (InputButtons)0xF0 | InputButtons.Jump };
            s.Sanitize(ref forged, 2);
            Assert.True(forged.MoveX * forged.MoveX + forged.MoveZ * forged.MoveZ <= 127 * 127);
            Assert.Equal(InputButtons.Jump, forged.Buttons);

            var min = new PlayerInput { Sequence = 7, MoveX = sbyte.MinValue };
            s.Sanitize(ref min, 3);
            Assert.Equal(-127, min.MoveX);
        }

        [Fact]
        public void EmotesAreRateLimited()
        {
            var s = new InputSanitizer(30);
            var e1 = new PlayerInput { Sequence = 1, Buttons = InputButtons.Emote };
            var e2 = new PlayerInput { Sequence = 2, Buttons = InputButtons.Emote };
            var e3 = new PlayerInput { Sequence = 3, Buttons = InputButtons.Emote };
            s.Sanitize(ref e1, 100);
            Assert.Equal(InputRejectReason.EmoteRateLimited, s.Sanitize(ref e2, 110));
            Assert.False(e2.Has(InputButtons.Emote));
            Assert.Equal(InputRejectReason.None, s.Sanitize(ref e3, 131));
        }
    }

    public class MovementTests
    {
        private static readonly MovementConfig Cfg = new MovementConfig();
        private const float Dt = 1f / 30f;

        private static CharacterState Grounded() => new CharacterState { Grounded = true };

        [Fact]
        public void RunSpeedNeverExceedsMaximum()
        {
            var s = Grounded();
            for (int i = 0; i < 120; i++)
            {
                MovementModel.ApplyInput(ref s, PlayerInput.FromAxes((uint)i + 1, 1, 1), Cfg, Dt, 30);
                MovementModel.Integrate(ref s, Dt, 0f);
                Assert.True(s.Velocity.HorizontalMagnitude <= Cfg.MaxRunSpeed + 0.05f);
            }
            Assert.True(s.Velocity.HorizontalMagnitude > Cfg.MaxRunSpeed * 0.95f);
        }

        [Fact]
        public void HoldingJumpDoesNotRepeatAndAirJumpIsImpossible()
        {
            var s = Grounded();
            int jumps = 0;
            for (int i = 0; i < 90; i++)
            {
                float vyBefore = s.Velocity.Y;
                MovementModel.ApplyInput(ref s, PlayerInput.FromAxes((uint)i + 1, 0, 0, InputButtons.Jump), Cfg, Dt, 30);
                if (s.Velocity.Y > vyBefore + 1f) jumps++;
                MovementModel.Integrate(ref s, Dt, 0f);
            }
            Assert.Equal(1, jumps);
        }

        [Fact]
        public void JumpClearsBrokenFloorboardGap()
        {
            // Airtime * run speed must exceed the widest gap in the MVP map (2.5 m) with margin.
            float airtime = 2 * Cfg.JumpVelocity / -Cfg.Gravity;
            Assert.True(airtime * Cfg.MaxRunSpeed > 2.5f * 1.4f);
        }

        [Fact]
        public void DiveHasCooldown()
        {
            var s = Grounded();
            s.Velocity = new Vec3(Cfg.MaxRunSpeed, 0, 0);
            MovementModel.ApplyInput(ref s, PlayerInput.FromAxes(1, 1, 0, InputButtons.Dive), Cfg, Dt, 30);
            Assert.True(s.Diving);
            Assert.True(s.DiveCooldownTicks > 0);
            // Land, then try to dive again immediately (fresh press).
            MovementModel.Integrate(ref s, Dt, null);
            s.Grounded = true;
            MovementModel.ApplyInput(ref s, PlayerInput.FromAxes(2, 1, 0), Cfg, Dt, 30);
            MovementModel.ApplyInput(ref s, PlayerInput.FromAxes(3, 1, 0, InputButtons.Dive), Cfg, Dt, 30);
            Assert.False(s.Diving);
        }

        [Fact]
        public void FallsWhereThereIsNoFloor()
        {
            var s = Grounded();
            for (int i = 0; i < 30; i++)
            {
                MovementModel.ApplyInput(ref s, default, Cfg, Dt, 30);
                MovementModel.Integrate(ref s, Dt, null);
            }
            Assert.True(s.Position.Y < -2f);
        }
    }
}
