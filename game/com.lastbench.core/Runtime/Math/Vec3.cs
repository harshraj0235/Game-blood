using System;

namespace LastBench.Core.Geometry
{
    /// <summary>Engine-agnostic vector. Unity adapters convert to/from UnityEngine.Vector3.</summary>
    [Serializable]
    public struct Vec3 : IEquatable<Vec3>
    {
        public float X, Y, Z;

        public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }

        public static readonly Vec3 Zero = new Vec3(0, 0, 0);

        public static Vec3 operator +(Vec3 a, Vec3 b) => new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vec3 operator -(Vec3 a, Vec3 b) => new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static Vec3 operator *(Vec3 a, float s) => new Vec3(a.X * s, a.Y * s, a.Z * s);

        public float Magnitude => (float)System.Math.Sqrt(X * X + Y * Y + Z * Z);
        public float HorizontalMagnitude => (float)System.Math.Sqrt(X * X + Z * Z);
        public Vec3 Horizontal => new Vec3(X, 0, Z);

        public static float HorizontalDistance(Vec3 a, Vec3 b) => (a - b).HorizontalMagnitude;

        public bool IsFinite => !(float.IsNaN(X) || float.IsNaN(Y) || float.IsNaN(Z) ||
                                   float.IsInfinity(X) || float.IsInfinity(Y) || float.IsInfinity(Z));

        public bool Equals(Vec3 other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object obj) => obj is Vec3 v && Equals(v);
        public override int GetHashCode() => (X.GetHashCode() * 397 ^ Y.GetHashCode()) * 397 ^ Z.GetHashCode();
        public override string ToString() => "(" + X.ToString("0.00") + ", " + Y.ToString("0.00") + ", " + Z.ToString("0.00") + ")";
    }

    /// <summary>Axis-aligned box used for checkpoints, hide zones, pickups and finish volumes.</summary>
    [Serializable]
    public struct Aabb
    {
        public Vec3 Min, Max;

        public Aabb(Vec3 min, Vec3 max) { Min = min; Max = max; }

        public static Aabb FromCenter(Vec3 center, Vec3 size)
        {
            var half = size * 0.5f;
            return new Aabb(center - half, center + half);
        }

        public Vec3 Center => (Min + Max) * 0.5f;

        public bool Contains(Vec3 p) =>
            p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y && p.Z >= Min.Z && p.Z <= Max.Z;

        public bool IsValid => Min.X <= Max.X && Min.Y <= Max.Y && Min.Z <= Max.Z;
    }
}
