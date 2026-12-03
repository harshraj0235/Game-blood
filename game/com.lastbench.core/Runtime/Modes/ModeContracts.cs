using System.Collections.Generic;
using LastBench.Core.Determinism;
using LastBench.Core.Geometry;

namespace LastBench.Core.Modes
{
    /// <summary>
    /// The authoritative world as the rules see it. On the dedicated server this is backed by the networked
    /// character bodies; in tests by the headless simulator. Rules only read positions and issue teleports.
    /// </summary>
    public interface IPlayerWorld
    {
        Vec3 GetPosition(string playerId);
        Vec3 GetVelocity(string playerId);
        void Teleport(string playerId, Vec3 position);
        /// <summary>Authoritative knockback from a hazard: sets velocity and blocks steering for the stun time.</summary>
        void Knockback(string playerId, Vec3 velocity, float stunSeconds);
    }

    /// <summary>What bots need from a mode: where to go and when to stand still.</summary>
    public interface IBotHints
    {
        bool TryGetTarget(string playerId, Vec3 position, out Vec3 target);
        bool ShouldHoldStill(string playerId, Vec3 position);
        /// <summary>True when a hazard the bot should jump over is about to reach it.</summary>
        bool ShouldJump(string playerId, Vec3 position);
    }

    public sealed class RoundContext
    {
        public TickClock Clock;
        public ulong Seed;
        public IReadOnlyList<string> Participants;
        public LevelLayout Layout;
        public IPlayerWorld World;
        public int StartTick;
    }

    public struct RoundStanding
    {
        public string PlayerId;
        /// <summary>1-based. Ties share a placement (1, 1, 3).</summary>
        public int Placement;
        public bool Completed;
        /// <summary>Mode-specific progress, used only for ordering and display.</summary>
        public float Progress;
    }

    public enum ModeEventType
    {
        CheckpointReached,
        Finished,
        Respawned,
        Caught,
        PageCollected,
        TeacherPhaseChanged,
        TileWarned,
        TileDropped,
        Eliminated,
        DifficultyIncreased,
        SweeperHit,
        RoundEnded,
    }

    /// <summary>Presentation event emitted by the rules; the server replicates these to clients for VFX/SFX/UI.</summary>
    public struct ModeEvent
    {
        public ModeEventType Type;
        public int Tick;
        public string PlayerId;
        public int Value;

        public override string ToString() => Tick + ":" + Type + ":" + PlayerId + ":" + Value;
    }

    public interface IGameModeRules
    {
        string ModeId { get; }
        void Begin(RoundContext context);
        void Tick(int tick);
        bool IsFinished { get; }
        IReadOnlyList<RoundStanding> GetStandings();
        IBotHints BotHints { get; }
        /// <summary>Floor height at a point, or null where there is no floor. Used by the headless simulator.</summary>
        float? GroundHeightAt(Vec3 position);
        List<ModeEvent> DrainEvents();
    }
}
