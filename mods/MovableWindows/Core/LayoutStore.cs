using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MovableWindowsCore
{
    /// <summary>
    /// The player's window layouts, keyed by the window's path in the scene ("Root/Canvas/Window"). Stored in a
    /// plain text file per PC: one line per window, numbers in invariant culture, the key last so it may contain
    /// any character except a line break. Unreadable lines are skipped, never fatal.
    /// </summary>
    public sealed class LayoutStore
    {
        public const string Header = "# Movable Windows: window positions and sizes on this PC. Delete this file to reset all windows.";
        public const string FormatLine = "v1";
        /// <summary>More windows than any game has; protects against a runaway file.</summary>
        public const int MaxRecords = 1000;
        public const int MaxKeyLength = 1000;

        private readonly Dictionary<string, LayoutRecord> records = new Dictionary<string, LayoutRecord>(StringComparer.Ordinal);

        public int Count => records.Count;

        /// <summary>Bumped on every change, so watchers can tell the list changed.</summary>
        public int Version { get; private set; }

        public IEnumerable<string> Keys => records.Keys;

        public bool TryGet(string key, out LayoutRecord r)
        {
            if (key == null) { r = LayoutRecord.Identity; return false; }
            return records.TryGetValue(key, out r);
        }

        /// <summary>
        /// Stores a layout. An identity layout removes the entry (nothing to remember). Invalid keys or records,
        /// and new keys beyond <see cref="MaxRecords"/>, change nothing. True if something changed.
        /// </summary>
        public bool Set(string key, LayoutRecord r)
        {
            if (!ValidKey(key) || !r.IsValid) return false;
            if (r.IsIdentity) return Remove(key);
            if (records.TryGetValue(key, out var old))
            {
                if (old.Equals(r)) return false;
            }
            else if (records.Count >= MaxRecords) return false;
            records[key] = r;
            Version++;
            return true;
        }

        public bool Remove(string key)
        {
            if (key == null || !records.Remove(key)) return false;
            Version++;
            return true;
        }

        public bool Clear()
        {
            if (records.Count == 0) return false;
            records.Clear();
            Version++;
            return true;
        }

        public static bool ValidKey(string key) =>
            !string.IsNullOrEmpty(key) && key.Length <= MaxKeyLength && key.IndexOf('\n') < 0 && key.IndexOf('\r') < 0
            && key.Trim().Length == key.Length;

        public string Serialize()
        {
            var keys = new List<string>(records.Keys);
            keys.Sort(StringComparer.Ordinal); // stable file: no reordering noise
            var sb = new StringBuilder();
            sb.Append(Header).Append('\n').Append(FormatLine).Append('\n');
            foreach (var k in keys)
            {
                var r = records[k];
                sb.Append(F(r.Dx)).Append('\t').Append(F(r.Dy)).Append('\t').Append(F(r.Dw)).Append('\t')
                  .Append(F(r.Dh)).Append('\t').Append(F(r.Scale)).Append('\t').Append(k).Append('\n');
            }
            return sb.ToString();
        }

        private static string F(float f) => f.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>Reads a file's text. Null, empty, an unknown format or broken lines give fewer records, never an error.</summary>
        public static LayoutStore Parse(string text)
        {
            var s = new LayoutStore();
            if (string.IsNullOrEmpty(text)) return s;
            var lines = text.Replace("\r\n", "\n").Split('\n');
            bool formatSeen = false;
            foreach (var raw in lines)
            {
                var line = raw.TrimEnd('\r');
                if (line.Length == 0 || line[0] == '#') continue;
                if (!formatSeen)
                {
                    if (line.Trim() != FormatLine) return s; // a newer or unknown format: start empty, do not guess
                    formatSeen = true;
                    continue;
                }
                var parts = line.Split(new[] { '\t' }, 6);
                if (parts.Length != 6) continue;
                if (!P(parts[0], out var dx) || !P(parts[1], out var dy) || !P(parts[2], out var dw)
                    || !P(parts[3], out var dh) || !P(parts[4], out var sc)) continue;
                s.Set(parts[5], new LayoutRecord(dx, dy, dw, dh, sc));
            }
            s.Version = 0;
            return s;
        }

        private static bool P(string t, out float v) =>
            float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && V2.Finite(v);

        /// <summary>
        /// File name for this PC. The computer name is hashed (FNV-1a), so a Documents folder synchronised between
        /// PCs still keeps one layout per PC, and the file name does not show the computer's name.
        /// </summary>
        public static string FileNameFor(string machineName) =>
            "layouts-" + Fnv1a((string.IsNullOrEmpty(machineName) ? "unknown" : machineName).ToUpperInvariant()).ToString("x8", CultureInfo.InvariantCulture) + ".txt";

        public static uint Fnv1a(string s)
        {
            uint h = 2166136261u;
            if (s == null) return h;
            for (int i = 0; i < s.Length; i++)
            {
                h ^= s[i];
                h *= 16777619u;
            }
            return h;
        }
    }
}
