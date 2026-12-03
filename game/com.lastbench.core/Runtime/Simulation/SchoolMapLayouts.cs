using System.Collections.Generic;
using LastBench.Core.Config;
using LastBench.Core.Geometry;
using LastBench.Core.Modes;

namespace LastBench.Core.Simulation
{
    /// <summary>
    /// Gameplay volumes of the MVP map, "Sunrise Senior Secondary" (an original, fictional school). Each mode uses
    /// one wing of the same map. In Unity these values are baked from scene markers by the layout baker; this
    /// copy is the greybox reference used by the headless simulator, bots tests and balancing.
    /// </summary>
    public static class SchoolMapLayouts
    {
        public static LevelLayout For(string modeId)
        {
            switch (modeId)
            {
                case ModeIds.EscapeTheClassroom: return Classroom();
                case ModeIds.TeacherIsComing: return Corridor();
                case ModeIds.CrazyObstacleRace: return GymArena();
                default: throw new System.ArgumentException(modeId);
            }
        }

        private static List<Vec3> GridSpawns(float cx, float z0, float y, int count, float spacing)
        {
            var list = new List<Vec3>();
            int perRow = 6;
            for (int i = 0; i < count; i++)
            {
                int row = i / perRow, col = i % perRow;
                list.Add(new Vec3(cx + (col - (perRow - 1) / 2f) * spacing, y, z0 + row * spacing));
            }
            return list;
        }

        /// <summary>Classroom -> broken floorboards -> bench maze -> corridor exit. Runs along +Z.</summary>
        public static LevelLayout Classroom()
        {
            var l = new LevelLayout
            {
                LayoutId = "school.classroom_escape",
                GroundY = 0,
                KillPlaneY = -8,
                FloorBounds = new Aabb(new Vec3(-8, -1, -2), new Vec3(8, 1, 82)),
                SpawnPoints = GridSpawns(0, 1, 0, 12, 1.6f),
                Finish = new Aabb(new Vec3(-8, -1, 76), new Vec3(8, 4, 82)),
            };
            l.FloorHoles.Add(new Aabb(new Vec3(-8, -1, 30), new Vec3(8, 1, 32.5f)));   // broken floorboards
            l.FloorHoles.Add(new Aabb(new Vec3(-8, -1, 52), new Vec3(8, 1, 54.5f)));   // open cable trench
            foreach (float z in new[] { 20f, 40f, 62f })
                l.Checkpoints.Add(new Aabb(new Vec3(-8, -1, z), new Vec3(8, 4, z + 3)));
            return l;
        }

        /// <summary>Staff-room corridor with lockers and desks to hide behind. Offset to the east wing.</summary>
        public static LevelLayout Corridor()
        {
            const float ox = 100f;
            var l = new LevelLayout
            {
                LayoutId = "school.teacher_corridor",
                GroundY = 0,
                KillPlaneY = -8,
                FloorBounds = new Aabb(new Vec3(ox - 7, -1, -2), new Vec3(ox + 7, 1, 52)),
                SpawnPoints = GridSpawns(ox, 1, 0, 12, 1.6f),
                Exit = new Aabb(new Vec3(ox - 7, -1, 46), new Vec3(ox + 7, 4, 52)),
            };
            l.PageZones.Add(Aabb.FromCenter(new Vec3(ox - 4, 0.5f, 14), new Vec3(3, 3, 3)));
            l.PageZones.Add(Aabb.FromCenter(new Vec3(ox + 4, 0.5f, 22), new Vec3(3, 3, 3)));
            l.PageZones.Add(Aabb.FromCenter(new Vec3(ox - 3, 0.5f, 31), new Vec3(3, 3, 3)));
            l.PageZones.Add(Aabb.FromCenter(new Vec3(ox + 3, 0.5f, 38), new Vec3(3, 3, 3)));
            foreach (float z in new[] { 10f, 18f, 26f, 34f, 42f })
            {
                l.HideZones.Add(Aabb.FromCenter(new Vec3(ox - 6, 1, z), new Vec3(2, 3, 2.5f))); // lockers
                l.HideZones.Add(Aabb.FromCenter(new Vec3(ox + 6, 1, z + 3), new Vec3(2, 3, 2.5f))); // desks
            }
            return l;
        }

        /// <summary>Gym floor of 8x8 tiles (2 m) above the "foam pit". Offset to the south wing.</summary>
        public static LevelLayout GymArena()
        {
            var origin = new Vec3(192, 0, -8);
            var l = new LevelLayout
            {
                LayoutId = "school.gym_tiles",
                GroundY = 0,
                KillPlaneY = -6,
                ArenaOrigin = origin,
                TileSize = 2f,
                ArenaColumns = 8,
                ArenaRows = 8,
                FloorBounds = new Aabb(new Vec3(192, -1, -8), new Vec3(208, 1, 8)),
            };
            for (int i = 0; i < 12; i++)
            {
                int c = 2 + (i % 4), r = 2 + (i / 4);
                l.SpawnPoints.Add(new Vec3(origin.X + (c + 0.5f) * 2f, 0, origin.Z + (r + 0.5f) * 2f));
            }
            return l;
        }
    }
}
