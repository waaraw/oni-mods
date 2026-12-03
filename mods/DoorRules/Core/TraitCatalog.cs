using System;
using System.Collections.Generic;

namespace DoorRulesCore
{
    public enum TraitGroup { Duplicant = 0, Bionic = 1 }

    /// <summary>One trait the game can give a Duplicant (from TUNING.DUPLICANTSTATS lists).</summary>
    public readonly struct TraitCandidate
    {
        public readonly string Id, Name;
        public readonly TraitGroup Group;
        /// <summary>False when the trait's DLC is not active or it is not in the trait database.</summary>
        public readonly bool Available;

        public TraitCandidate(string id, string name, TraitGroup group, bool available = true)
        {
            Id = id; Name = name; Group = group; Available = available;
        }
    }

    /// <summary>
    /// The trait dropdowns offer only Duplicant traits and Bionic traits: the game's
    /// good, bad, need, stress, joy, gene-shuffler and special trait lists, plus bionic bug and bionic booster traits.
    /// Internal traits (critter/plant traits, congenital personality markers such as "Joshua", "None", "INVALID")
    /// are not offered. Order: Duplicant traits A-Z, then Bionic traits A-Z.
    /// </summary>
    public static class TraitCatalog
    {
        /// <summary>Placeholder ids in the game's lists, never real traits.</summary>
        public static readonly string[] Placeholders = { "None", "INVALID" };

        public static List<KeyValuePair<string, string>> Build(IEnumerable<TraitCandidate> candidates)
        {
            var dupe = new List<TraitCandidate>();
            var bionic = new List<TraitCandidate>();
            var seen = new HashSet<string>();
            if (candidates != null)
                foreach (var c in candidates)
                {
                    if (!c.Available || string.IsNullOrEmpty(c.Id) || Array.IndexOf(Placeholders, c.Id) >= 0) continue;
                    if (!seen.Add(c.Id)) continue; // a trait in two lists: the first group wins
                    (c.Group == TraitGroup.Bionic ? bionic : dupe).Add(c);
                }
            Comparison<TraitCandidate> byName = (a, b) =>
            {
                int r = string.Compare(Label(a), Label(b), StringComparison.CurrentCultureIgnoreCase);
                return r != 0 ? r : string.CompareOrdinal(a.Id, b.Id);
            };
            dupe.Sort(byName);
            bionic.Sort(byName);
            var list = new List<KeyValuePair<string, string>>(dupe.Count + bionic.Count);
            foreach (var c in dupe) list.Add(new KeyValuePair<string, string>(c.Id, Label(c)));
            foreach (var c in bionic) list.Add(new KeyValuePair<string, string>(c.Id, Label(c)));
            return list;
        }

        private static string Label(TraitCandidate c) => Labels.Display(c.Name, c.Id);
    }
}
