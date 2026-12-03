using System;

namespace LastBench.Core.Determinism
{
    /// <summary>
    /// Small, portable PRNG (xorshift64*) seeded via SplitMix64. Produces the same sequence on every
    /// platform and runtime (Mono, IL2CPP, CoreCLR), unlike System.Random whose algorithm is not specified.
    /// Use it for anything the server and tests must reproduce: hazard schedules, teacher timings, bots.
    /// Not cryptographically secure: never use it for tokens, codes or secrets.
    /// </summary>
    public sealed class DeterministicRandom
    {
        private ulong _state;

        public DeterministicRandom(ulong seed)
        {
            _state = SplitMix64(ref seed);
            if (_state == 0) _state = 0x9E3779B97F4A7C15UL;
        }

        public static ulong SplitMix64(ref ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            ulong z = x;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>Derives an independent child seed, e.g. one per bot or per round.</summary>
        public static ulong Derive(ulong seed, ulong salt)
        {
            ulong x = seed ^ (salt * 0xD1B54A32D192ED03UL);
            return SplitMix64(ref x);
        }

        public ulong NextULong()
        {
            _state ^= _state >> 12;
            _state ^= _state << 25;
            _state ^= _state >> 27;
            return _state * 0x2545F4914F6CDD1DUL;
        }

        public uint NextUInt() => (uint)(NextULong() >> 32);

        /// <summary>Uniform float in [0, 1).</summary>
        public float NextFloat() => (NextUInt() >> 8) * (1.0f / 16777216.0f);

        public float Range(float minInclusive, float maxExclusive) =>
            minInclusive + (maxExclusive - minInclusive) * NextFloat();

        /// <summary>Uniform int in [minInclusive, maxExclusive).</summary>
        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) throw new ArgumentOutOfRangeException(nameof(maxExclusive));
            ulong span = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)(NextULong() % span));
        }

        public bool Chance(float probability) => NextFloat() < probability;
    }
}
