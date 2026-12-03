using System;

namespace LastBench.Core.Config
{
    [Serializable]
    public sealed class EscapeClassroomConfig
    {
        public float TimeLimitSeconds = 150f;
        /// <summary>Round ends when this fraction of participants has finished (rounded up, at least 1).</summary>
        public float FinishFractionToEnd = 0.75f;
        /// <summary>After the first finisher, everyone else gets this long before the round closes.</summary>
        public float AfterFirstFinishSeconds = 30f;

        public ConfigErrors Validate()
        {
            var e = new ConfigErrors();
            e.Require(TimeLimitSeconds >= 30 && TimeLimitSeconds <= 600, "Escape TimeLimitSeconds must be in [30, 600]");
            e.Require(FinishFractionToEnd > 0 && FinishFractionToEnd <= 1, "FinishFractionToEnd must be in (0, 1]");
            e.Require(AfterFirstFinishSeconds >= 5, "AfterFirstFinishSeconds must be >= 5");
            return e;
        }
    }

    [Serializable]
    public sealed class TeacherIsComingConfig
    {
        public float TimeLimitSeconds = 150f;
        public float CalmMinSeconds = 2f;
        public float CalmMaxSeconds = 4.5f;
        /// <summary>Audible + visual cue ("footsteps") before the teacher turns.</summary>
        public float WarningSeconds = 1.2f;
        public float WatchingSeconds = 2.5f;
        /// <summary>Grace after the teacher turns, covering human reaction time and network latency.</summary>
        public float WatchGraceSeconds = 0.35f;
        /// <summary>Horizontal speed above which a visible player is caught while the teacher watches.</summary>
        public float CaughtSpeedThreshold = 0.75f;
        public int PagesRequired = 3;
        public float AfterFirstFinishSeconds = 30f;
        public float FinishFractionToEnd = 0.75f;

        public ConfigErrors Validate()
        {
            var e = new ConfigErrors();
            e.Require(TimeLimitSeconds >= 30, "Teacher TimeLimitSeconds must be >= 30");
            e.Require(CalmMinSeconds > 0 && CalmMaxSeconds >= CalmMinSeconds, "Calm range invalid");
            e.Require(WarningSeconds >= 0.8f, "WarningSeconds must be >= 0.8 so the cue is fair");
            e.Require(WatchingSeconds > WatchGraceSeconds, "WatchingSeconds must exceed WatchGraceSeconds");
            e.Require(WatchGraceSeconds >= 0.2f, "WatchGraceSeconds must be >= 0.2 (reaction + latency)");
            e.Require(CaughtSpeedThreshold > 0.1f, "CaughtSpeedThreshold must be > 0.1");
            e.Require(PagesRequired >= 0, "PagesRequired must be >= 0");
            e.Require(FinishFractionToEnd > 0 && FinishFractionToEnd <= 1, "FinishFractionToEnd must be in (0, 1]");
            return e;
        }
    }

    [Serializable]
    public sealed class CrazyObstacleRaceConfig
    {
        public float TimeLimitSeconds = 120f;
        /// <summary>Round ends when this many or fewer remain (at least 1).</summary>
        public float SurvivorFractionToEnd = 0.25f;
        public float FirstDropAfterSeconds = 6f;
        public float DropIntervalStartSeconds = 3f;
        public float DropIntervalMinSeconds = 0.9f;
        public float DifficultyStepSeconds = 15f;
        public int MaxDifficulty = 6;
        public float TileWarningSeconds = 1.5f;
        public int TilesPerDropStart = 2;
        public float MinRemainingTileFraction = 0.12f;
        /// <summary>The janitor's spinning broom ("Duster Sweep"), active from this difficulty level.</summary>
        public int SweeperFromDifficulty = 1;
        public float SweeperBaseSpeedRadPerSec = 1.0f;
        public float SweeperSpeedPerDifficulty = 0.15f;
        /// <summary>Players whose feet are higher than this above the floor clear the broom.</summary>
        public float SweeperClearHeight = 0.45f;
        public float SweeperKnockbackSpeed = 9f;
        public float SweeperStunSeconds = 0.6f;

        public ConfigErrors Validate()
        {
            var e = new ConfigErrors();
            e.Require(TimeLimitSeconds >= 30, "Survival TimeLimitSeconds must be >= 30");
            e.Require(SurvivorFractionToEnd > 0 && SurvivorFractionToEnd < 1, "SurvivorFractionToEnd must be in (0, 1)");
            e.Require(DropIntervalMinSeconds > 0 && DropIntervalStartSeconds >= DropIntervalMinSeconds, "Drop interval invalid");
            e.Require(TileWarningSeconds >= 0.8f, "TileWarningSeconds must be >= 0.8 so drops are readable");
            e.Require(TilesPerDropStart >= 1, "TilesPerDropStart must be >= 1");
            e.Require(MaxDifficulty >= 1, "MaxDifficulty must be >= 1");
            e.Require(MinRemainingTileFraction > 0 && MinRemainingTileFraction < 1, "MinRemainingTileFraction must be in (0, 1)");
            e.Require(SweeperBaseSpeedRadPerSec > 0 && SweeperBaseSpeedRadPerSec + SweeperSpeedPerDifficulty * MaxDifficulty <= 3.2f,
                "Sweeper must stay slow enough to jump (<= 3.2 rad/s at max difficulty)");
            e.Require(SweeperClearHeight > 0.1f, "SweeperClearHeight must be > 0.1");
            return e;
        }
    }
}
