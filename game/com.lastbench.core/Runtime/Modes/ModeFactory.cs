using System;
using LastBench.Core.Config;

namespace LastBench.Core.Modes
{
    /// <summary>Holds every mode's tuning and creates rule instances by id.</summary>
    [Serializable]
    public sealed class GameRulesConfig
    {
        public MatchConfig Match = new MatchConfig();
        public MovementConfig Movement = new MovementConfig();
        public EscapeClassroomConfig Escape = new EscapeClassroomConfig();
        public TeacherIsComingConfig Teacher = new TeacherIsComingConfig();
        public CrazyObstacleRaceConfig ObstacleRace = new CrazyObstacleRaceConfig();

        public ConfigErrors ValidateAll()
        {
            var all = new ConfigErrors();
            foreach (var e in new[] { Match.Validate(), Movement.Validate(), Escape.Validate(), Teacher.Validate(), ObstacleRace.Validate() })
                foreach (var msg in e.Errors) all.Require(false, msg);
            return all;
        }

        public IGameModeRules CreateRules(string modeId)
        {
            switch (modeId)
            {
                case ModeIds.EscapeTheClassroom: return new EscapeTheClassroomRules(Escape);
                case ModeIds.TeacherIsComing: return new TeacherIsComingRules(Teacher);
                case ModeIds.CrazyObstacleRace: return new CrazyObstacleRaceRules(ObstacleRace);
                default: throw new ArgumentException("Unknown mode id: " + modeId, nameof(modeId));
            }
        }
    }
}
