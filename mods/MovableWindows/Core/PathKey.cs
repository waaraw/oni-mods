using System.Collections.Generic;
using System.Text;

namespace MovableWindowsCore
{
    /// <summary>
    /// A window's identity across game sessions: its object names from the scene root, as "/Root/Canvas/Window"
    /// (the form GameObject.Find takes, so finding it again allocates nothing).
    /// </summary>
    public static class PathKey
    {
        /// <summary>The key, or null when a name cannot be part of a path (empty, '/', line breaks, spaces at the ends).</summary>
        public static string Build(IReadOnlyList<string> namesFromRoot)
        {
            if (namesFromRoot == null || namesFromRoot.Count == 0) return null;
            var sb = new StringBuilder();
            for (int i = 0; i < namesFromRoot.Count; i++)
            {
                var n = namesFromRoot[i];
                if (string.IsNullOrEmpty(n) || n.IndexOf('/') >= 0 || n.IndexOf('\n') >= 0 || n.IndexOf('\r') >= 0
                    || n.Trim().Length != n.Length) return null;
                sb.Append('/').Append(n);
            }
            var key = sb.ToString();
            return LayoutStore.ValidKey(key) ? key : null;
        }

        /// <summary>True if the window <paramref name="key"/> is the screen at <paramref name="screenKey"/> or inside it.</summary>
        public static bool IsWithin(string key, string screenKey)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(screenKey)) return false;
            if (key.Length == screenKey.Length) return string.CompareOrdinal(key, screenKey) == 0;
            return key.Length > screenKey.Length && key[screenKey.Length] == '/'
                   && string.CompareOrdinal(key, 0, screenKey, 0, screenKey.Length) == 0;
        }
    }
}
