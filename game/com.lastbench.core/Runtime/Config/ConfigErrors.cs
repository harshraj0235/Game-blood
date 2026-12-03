using System.Collections.Generic;

namespace LastBench.Core.Config
{
    /// <summary>Collects validation errors. Configs are validated at load time in the client, on the server and in CI.</summary>
    public sealed class ConfigErrors
    {
        private readonly List<string> _errors = new List<string>();
        public IReadOnlyList<string> Errors => _errors;
        public bool Ok => _errors.Count == 0;

        public void Require(bool condition, string message)
        {
            if (!condition) _errors.Add(message);
        }

        public override string ToString() => string.Join("\n", _errors);
    }
}
