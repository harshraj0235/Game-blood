using System;
using System.Collections.Generic;

namespace LastBench.Core.Config
{
    /// <summary>Match-level rules shared by matchmaking, the game server and bots.</summary>
    [Serializable]
    public sealed class MatchConfig
    {
        public int MinPlayers = 8;
        public int MaxPlayers = 12;
        public int TickRate = 30;
        public float CountdownSeconds = 3f;
        public float RoundResultsSeconds = 5f;
        public float ReconnectGraceSeconds = 45f;

        /// <summary>Wait this long for humans in an open lobby before filling with bots.</summary>
        public float LobbyFillWithBotsAfterSeconds = 20f;

        /// <summary>Points awarded per round placement (index 0 = 1st place). Placements past the end get the last value.</summary>
        public int[] PointsByPlacement = { 12, 10, 8, 7, 6, 5, 4, 3, 2, 2, 1, 1 };

        /// <summary>Mode ids played in order. MVP default: one round of each mode.</summary>
        public List<string> RoundModes = new List<string> { ModeIds.EscapeTheClassroom, ModeIds.TeacherIsComing, ModeIds.CrazyObstacleRace };

        public int PointsFor(int placement)
        {
            if (placement < 1) throw new ArgumentOutOfRangeException(nameof(placement));
            int i = System.Math.Min(placement - 1, PointsByPlacement.Length - 1);
            return PointsByPlacement[i];
        }

        public ConfigErrors Validate()
        {
            var e = new ConfigErrors();
            e.Require(MinPlayers >= 1 && MinPlayers <= MaxPlayers, "MinPlayers must be in [1, MaxPlayers]");
            e.Require(MaxPlayers >= 2 && MaxPlayers <= 12, "MaxPlayers must be in [2, 12] (MVP server budget)");
            e.Require(TickRate >= 10 && TickRate <= 60, "TickRate must be in [10, 60]");
            e.Require(CountdownSeconds >= 1, "CountdownSeconds must be >= 1");
            e.Require(ReconnectGraceSeconds >= 5, "ReconnectGraceSeconds must be >= 5");
            e.Require(PointsByPlacement != null && PointsByPlacement.Length > 0, "PointsByPlacement must not be empty");
            if (PointsByPlacement != null)
                for (int i = 1; i < PointsByPlacement.Length; i++)
                    e.Require(PointsByPlacement[i] <= PointsByPlacement[i - 1], "PointsByPlacement must be non-increasing");
            e.Require(RoundModes != null && RoundModes.Count > 0, "RoundModes must not be empty");
            if (RoundModes != null)
                foreach (var m in RoundModes) e.Require(ModeIds.IsKnown(m), "Unknown mode id: " + m);
            return e;
        }
    }

    public static class ModeIds
    {
        public const string EscapeTheClassroom = "escape_classroom";
        public const string TeacherIsComing = "teacher_coming";
        public const string CrazyObstacleRace = "crazy_obstacle_race";

        public static bool IsKnown(string id) =>
            id == EscapeTheClassroom || id == TeacherIsComing || id == CrazyObstacleRace;
    }
}
