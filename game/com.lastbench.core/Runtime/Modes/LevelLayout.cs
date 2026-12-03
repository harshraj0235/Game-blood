using System;
using System.Collections.Generic;
using LastBench.Core.Config;
using LastBench.Core.Geometry;

namespace LastBench.Core.Modes
{
    /// <summary>
    /// Gameplay-relevant geometry of one round's map, baked from scene markers in Unity (or written by hand
    /// for tests). Visual geometry stays in the scene; only volumes the rules need are listed here.
    /// </summary>
    [Serializable]
    public sealed class LevelLayout
    {
        public string LayoutId = "";
        public List<Vec3> SpawnPoints = new List<Vec3>();
        public float GroundY;
        public float KillPlaneY = -10f;
        /// <summary>Walkable floor footprint (XZ). Outside it there is no floor.</summary>
        public Aabb FloorBounds;
        /// <summary>Gaps in the floor (broken floorboards, open pits). Only XZ is used.</summary>
        public List<Aabb> FloorHoles = new List<Aabb>();

        // Escape the Classroom
        public List<Aabb> Checkpoints = new List<Aabb>();
        public Aabb Finish;

        // Teacher Is Coming
        public List<Aabb> PageZones = new List<Aabb>();
        public List<Aabb> HideZones = new List<Aabb>();
        public Aabb Exit;

        // Crazy Obstacle Race (tile arena)
        public Vec3 ArenaOrigin;
        public float TileSize = 2f;
        public int ArenaColumns;
        public int ArenaRows;

        public ConfigErrors ValidateFor(string modeId, int maxPlayers)
        {
            var e = new ConfigErrors();
            e.Require(SpawnPoints.Count >= maxPlayers, LayoutId + ": needs at least " + maxPlayers + " spawn points");
            e.Require(KillPlaneY < GroundY, LayoutId + ": kill plane must be below the ground");
            if (modeId == ModeIds.EscapeTheClassroom)
            {
                e.Require(Finish.IsValid && Finish.Max.X > Finish.Min.X, LayoutId + ": finish volume missing");
                foreach (var c in Checkpoints) e.Require(c.IsValid, LayoutId + ": invalid checkpoint");
            }
            else if (modeId == ModeIds.TeacherIsComing)
            {
                e.Require(Exit.IsValid && Exit.Max.X > Exit.Min.X, LayoutId + ": exit volume missing");
                e.Require(HideZones.Count > 0, LayoutId + ": teacher mode needs hide zones");
            }
            else if (modeId == ModeIds.CrazyObstacleRace)
            {
                e.Require(ArenaColumns >= 3 && ArenaRows >= 3, LayoutId + ": arena must be at least 3x3");
                e.Require(TileSize >= 1f, LayoutId + ": TileSize must be >= 1");
            }
            return e;
        }

        public bool IsOverFloor(Vec3 p)
        {
            if (!InXZ(FloorBounds, p)) return false;
            foreach (var h in FloorHoles) if (InXZ(h, p)) return false;
            return true;
        }

        private static bool InXZ(Aabb b, Vec3 p) => p.X >= b.Min.X && p.X <= b.Max.X && p.Z >= b.Min.Z && p.Z <= b.Max.Z;
    }
}
