// NOT YET COMPILED: written without a Unity Editor in the environment. Verify on first import (see ROADMAP.md).
using LastBench.Core.Modes;
using UnityEngine;

namespace LastBench.Client.Config
{
    /// <summary>
    /// Designer-facing wrapper around the engine-agnostic <see cref="GameRulesConfig"/>. The same values are
    /// exported to JSON for the dedicated server build, so client and server always run identical rules.
    /// </summary>
    [CreateAssetMenu(menuName = "Last Bench Legends/Game Rules", fileName = "GameRules")]
    public sealed class GameRulesAsset : ScriptableObject
    {
        [SerializeField] private GameRulesConfig rules = new GameRulesConfig();

        public GameRulesConfig Rules => rules;

        private void OnValidate()
        {
            var errors = rules.ValidateAll();
            if (!errors.Ok) Debug.LogWarning($"[{name}] invalid rules:\n{errors}", this);
        }
    }
}
