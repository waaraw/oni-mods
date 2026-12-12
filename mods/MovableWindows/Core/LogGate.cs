using System;
using System.Collections.Generic;

namespace MovableWindowsCore
{
    /// <summary>Rate-limited logging: each distinct error once, at most a fixed number overall.</summary>
    public sealed class LogGate
    {
        private readonly int maxDistinct;
        private readonly HashSet<string> seen = new HashSet<string>();
        public LogGate(int maxDistinct = 50) => this.maxDistinct = Math.Max(0, maxDistinct);

        public static string Key(string where, string errorType, string message) =>
            (where ?? "") + "|" + (errorType ?? "") + "|" + (message ?? "");

        /// <summary>True if this error should be written now.</summary>
        public bool ShouldLog(string key) => seen.Count < maxDistinct && seen.Add(key ?? "");
    }
}
