// NOT YET COMPILED: written without a Unity Editor in the environment. Verify on first import (see ROADMAP.md).
using UnityEngine;

namespace LastBench.Client.Config
{
    public enum DeploymentEnvironment { Development, Staging, Production }

    /// <summary>
    /// Backend endpoints per environment. Contains no secrets: the Nakama "server key" is a public client
    /// identifier, not a credential. Runtime secrets (http key, signing keys) exist only on servers.
    /// One asset per environment; the build pipeline selects which one ships (BUILD_AND_RELEASE.md).
    /// </summary>
    [CreateAssetMenu(menuName = "Last Bench Legends/Environment Config", fileName = "Environment")]
    public sealed class EnvironmentConfigAsset : ScriptableObject
    {
        public DeploymentEnvironment environment = DeploymentEnvironment.Development;
        public string backendScheme = "http";
        public string backendHost = "127.0.0.1";
        public int backendPort = 7350;
        public string clientServerKey = "defaultkey";
        [Tooltip("Verbose logging and debug menus. Must be false for Production.")]
        public bool developerTools = true;

        private void OnValidate()
        {
            if (environment == DeploymentEnvironment.Production)
            {
                if (backendScheme != "https") Debug.LogError("Production must use https", this);
                if (developerTools) Debug.LogError("Production must not ship developer tools", this);
                if (clientServerKey == "defaultkey") Debug.LogError("Production must not use Nakama's default server key", this);
            }
        }
    }
}
