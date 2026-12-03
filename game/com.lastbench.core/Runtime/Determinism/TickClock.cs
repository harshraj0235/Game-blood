using System;

namespace LastBench.Core.Determinism
{
    /// <summary>Converts between seconds and fixed simulation ticks. All rules run on integer ticks.</summary>
    public readonly struct TickClock
    {
        public readonly int TickRate;

        public TickClock(int tickRate)
        {
            if (tickRate < 10 || tickRate > 120) throw new ArgumentOutOfRangeException(nameof(tickRate));
            TickRate = tickRate;
        }

        public float DeltaTime => 1f / TickRate;

        /// <summary>Rounds up so that a duration is never shorter than requested.</summary>
        public int SecondsToTicks(float seconds) => seconds <= 0f ? 0 : (int)Math.Ceiling(seconds * TickRate - 1e-4f);

        public float TicksToSeconds(int ticks) => ticks / (float)TickRate;
    }
}
