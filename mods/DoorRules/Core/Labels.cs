using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DoorRulesCore
{
    /// <summary>Display names for attributes, traits and skills.</summary>
    public static class Labels
    {
        private static readonly Regex Tags = new Regex("<.*?>", RegexOptions.Compiled);
        private static readonly Regex CamelSplit = new Regex("(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", RegexOptions.Compiled);

        /// <summary>The game's Strings.Get returns "MISSING.STRINGS..." for unknown keys.</summary>
        public static bool IsMissing(string s) =>
            string.IsNullOrWhiteSpace(s) || s.StartsWith("MISSING", StringComparison.Ordinal);

        /// <summary>Removes rich-text tags such as &lt;link="X"&gt;...&lt;/link&gt;.</summary>
        public static string StripTags(string s) => s == null ? "" : Tags.Replace(s, "").Trim();

        /// <summary>"GermResistance" -> "Germ Resistance", "QualityOfLife" -> "Quality Of Life".</summary>
        public static string Prettify(string id)
        {
            if (string.IsNullOrEmpty(id)) return "?";
            return CamelSplit.Replace(id.Replace('_', ' '), " ").Trim();
        }

        /// <summary>Game name with tags removed; the prettified id when the name is missing or empty.</summary>
        public static string Display(string name, string id)
        {
            if (IsMissing(name)) return Prettify(id);
            var clean = StripTags(name);
            return clean.Length == 0 ? Prettify(id) : clean;
        }

        public static string AttributeNameKey(string id) =>
            "STRINGS.DUPLICANTS.ATTRIBUTES." + (id ?? "").ToUpperInvariant() + ".NAME";

        /// <summary>
        /// Attribute name: the resolved name, else a fresh string-table lookup (lookup returns null when not
        /// found), else the prettified id. A throwing lookup counts as not found.
        /// </summary>
        public static string AttributeDisplay(string name, string id, Func<string, string> lookup)
        {
            if (!IsMissing(name)) return Display(name, id);
            if (lookup != null)
            {
                string fresh = null;
                try { fresh = lookup(AttributeNameKey(id)); } catch { /* treat as missing */ }
                if (!IsMissing(fresh)) return Display(fresh, id);
            }
            return Prettify(id);
        }
    }

    /// <summary>How the game shows an attribute (mapped from Klei.AI.Attribute.Display by the game layer).</summary>
    public enum AttrVisibility { Skill, Visible, Hidden }

    public readonly struct AttrEntry
    {
        public readonly string Id;
        public readonly string Label;
        public readonly AttrVisibility Visibility;
        public AttrEntry(string id, string label, AttrVisibility visibility) { Id = id; Label = label; Visibility = visibility; }
    }

    /// <summary>The attribute picker's list: skill attributes first, then other visible ones; hidden ones dropped.</summary>
    /// <summary>
    /// The attribute dropdown offers only the Duplicant skill attributes: those the game marks Display.Skill and
    /// lists under "Skills" in a Duplicant's tooltip. Other attributes
    /// (Germ Resistance, Carrying Capacity, ...) are not offered. Alphabetical by the shown name,
    /// so it stays alphabetical in every language; skill attributes from other mods are sorted in too.
    /// </summary>
    public static class AttributeCatalog
    {
        public static List<KeyValuePair<string, string>> Build(IEnumerable<AttrEntry> all)
        {
            var list = new List<KeyValuePair<string, string>>();
            if (all == null) return list;
            var seen = new HashSet<string>();
            foreach (var e in all)
            {
                if (string.IsNullOrEmpty(e.Id) || e.Visibility != AttrVisibility.Skill || !seen.Add(e.Id)) continue;
                list.Add(new KeyValuePair<string, string>(e.Id, e.Label));
            }
            list.Sort((a, b) =>
            {
                int r = string.Compare(a.Value, b.Value, StringComparison.CurrentCultureIgnoreCase);
                return r != 0 ? r : string.CompareOrdinal(a.Key, b.Key);
            });
            return list;
        }
    }
}