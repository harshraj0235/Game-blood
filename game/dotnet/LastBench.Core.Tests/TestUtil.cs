using System.Collections.Generic;
using LastBench.Core.Determinism;
using LastBench.Core.Geometry;
using LastBench.Core.Modes;
using LastBench.Core.Simulation;

namespace LastBench.Core.Tests
{
    /// <summary>A world whose positions tests set directly, to drive rules precisely.</summary>
    internal sealed class ScriptedWorld : IPlayerWorld
    {
        public readonly Dictionary<string, Vec3> Pos = new Dictionary<string, Vec3>();
        public readonly Dictionary<string, Vec3> Vel = new Dictionary<string, Vec3>();
        public readonly List<string> Teleports = new List<string>();

        public Vec3 GetPosition(string id) => Pos.TryGetValue(id, out var p) ? p : Vec3.Zero;
        public Vec3 GetVelocity(string id) => Vel.TryGetValue(id, out var v) ? v : Vec3.Zero;
        public void Teleport(string id, Vec3 p) { Pos[id] = p; Vel[id] = Vec3.Zero; Teleports.Add(id); }
        public readonly List<string> Knocked = new List<string>();
        public void Knockback(string id, Vec3 v, float stun) { Vel[id] = v; Knocked.Add(id); }
    }

    internal static class TestUtil
    {
        public static readonly TickClock Clock = new TickClock(30);

        public static List<string> Players(int n)
        {
            var l = new List<string>();
            for (int i = 0; i < n; i++) l.Add("p" + i.ToString("00"));
            return l;
        }

        public static RoundContext Context(string modeId, ScriptedWorld world, int players, ulong seed = 42) => new RoundContext
        {
            Clock = Clock,
            Seed = seed,
            Participants = Players(players),
            Layout = SchoolMapLayouts.For(modeId),
            World = world,
            StartTick = 0,
        };
    }
}
