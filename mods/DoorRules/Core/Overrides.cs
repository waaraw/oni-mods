using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DoorRulesCore
{
    /// <summary>Per-Duplicant override modes, as stored in the save.</summary>
    public static class OverrideMode
    {
        public const int FollowRules = 0, AlwaysAllow = 1, AlwaysBlock = 2;
        public const int Count = 3;

        /// <summary>Unknown values (e.g. from a newer mod version) count as FollowRules.</summary>
        public static int Normalize(int mode) => mode >= 0 && mode < Count ? mode : FollowRules;

        /// <summary>Button cycle: Follow rules -> Always allow -> Always block -> Follow rules.</summary>
        public static int Next(int mode) => (Normalize(mode) + 1) % Count;
    }

    /// <summary>
    /// Save format of DoorRules.OverrideData: "id:mode;id:mode". Must stay readable by older and newer
    /// versions: never change the separators. Bad parts are skipped, never thrown on.
    /// </summary>
    public static class OverrideCodec
    {
        public static Dictionary<int, int> Parse(string data)
        {
            var result = new Dictionary<int, int>();
            if (string.IsNullOrEmpty(data)) return result;
            foreach (var part in data.Split(';'))
            {
                var kv = part.Split(':');
                if (kv.Length == 2
                    && int.TryParse(kv[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var k)
                    && int.TryParse(kv[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
                    result[k] = v; // last one wins
            }
            return result;
        }

        /// <summary>Sorted by id so the same overrides always give the same string. FollowRules is omitted.</summary>
        public static string Serialize(IDictionary<int, int> overrides)
        {
            if (overrides == null || overrides.Count == 0) return "";
            var keys = new List<int>(overrides.Keys);
            keys.Sort();
            var sb = new StringBuilder();
            foreach (var k in keys)
            {
                int mode = overrides[k];
                if (mode == OverrideMode.FollowRules) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(k.ToString(CultureInfo.InvariantCulture)).Append(':')
                  .Append(mode.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>Returns the data with one Duplicant's mode set; FollowRules removes the entry.</summary>
        public static string With(string data, int key, int mode)
        {
            var map = Parse(data);
            if (mode == OverrideMode.FollowRules) map.Remove(key); else map[key] = mode;
            return Serialize(map);
        }

        public static int Get(IDictionary<int, int> overrides, int key) =>
            overrides != null && overrides.TryGetValue(key, out var m) ? m : OverrideMode.FollowRules;
    }
}
