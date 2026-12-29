using System.Collections.Generic;

namespace DoorRulesCore
{
    /// <summary>
    /// Which rule types are offered, from the Mods screen Options.
    /// A type that is off is hidden in the Door Rules window AND not applied; values saved on doors are kept, so
    /// turning it back on restores them.
    /// </summary>
    public readonly struct RuleCategories
    {
        public readonly bool Attribute, Traits, Skill;

        public RuleCategories(bool attribute, bool traits, bool skill)
        {
            Attribute = attribute; Traits = traits; Skill = skill;
        }

        /// <summary>The default (no config file, unreadable file): everything on, as before the option existed.</summary>
        public static RuleCategories All => new RuleCategories(true, true, true);

        public bool AnyEnabled => Attribute || Traits || Skill;

        /// <summary>The rules that actually apply: types that are off are blanked.</summary>
        public RuleSet Filter(in RuleSet r) => new RuleSet(
            Attribute ? r.MinAttribute : "", Attribute ? r.MinValue : 0f,
            Traits ? r.RequiredTrait : "", Traits ? r.ForbiddenTrait : "",
            Skill ? r.RequiredSkill : "", r.Invert);
    }

    /// <summary>One door's editable settings, as the Door Rules window sees them. Implemented by DoorRules.</summary>
    public interface IRuleSettings
    {
        string MinAttribute { get; set; }
        float MinValue { get; set; }
        string RequiredTrait { get; set; }
        string ForbiddenTrait { get; set; }
        string RequiredSkill { get; set; }
        /// <summary>The "Invert" checkbox of each rule.</summary>
        RuleInvert Invert { get; set; }
        /// <summary>Checkbox: the rules decide alone, ignoring the door's default access.</summary>
        bool OverrideDefault { get; set; }
        /// <summary>Called after every change: re-evaluate the door soon.</summary>
        void MarkChanged();
    }

    /// <summary>One dropdown entry. Id "" = None.</summary>
    public sealed class ChoiceItem
    {
        public readonly string Id, Name;
        /// <summary>A saved id that is not in the list (e.g. its DLC was removed). Shown, never written back.</summary>
        public readonly bool Unknown;

        public ChoiceItem(string id, string name, bool unknown = false)
        {
            Id = id ?? ""; Name = name ?? ""; Unknown = unknown;
        }

        public bool IsNone => Id.Length == 0;
        public override string ToString() => Name;
    }

    /// <summary>
    /// Everything the Door Rules window does, without any game or UI types: each control calls one method here.
    /// Rules: invalid input never changes a setting; an Unknown entry never overwrites the saved id; every change
    /// calls MarkChanged.
    /// </summary>
    public static class RulesForm
    {
        public const string NoneLabel = "None";
        public const string UnknownSuffix = " (?)";

        /// <summary>Dropdown entries: None first, then the options in order. Empty or repeated ids are skipped.</summary>
        public static List<ChoiceItem> BuildChoices(IList<KeyValuePair<string, string>> options)
        {
            var list = new List<ChoiceItem> { new ChoiceItem("", NoneLabel) };
            if (options == null) return list;
            var seen = new HashSet<string>();
            foreach (var kv in options)
            {
                if (string.IsNullOrEmpty(kv.Key) || !seen.Add(kv.Key)) continue;
                list.Add(new ChoiceItem(kv.Key, string.IsNullOrEmpty(kv.Value) ? Labels.Prettify(kv.Key) : kv.Value));
            }
            return list;
        }

        /// <summary>The entry to show for a saved id: None for "", the list entry, or an Unknown "Name (?)" entry.</summary>
        public static ChoiceItem FindChoice(List<ChoiceItem> choices, string id)
        {
            id = id ?? "";
            if (choices != null)
                foreach (var c in choices)
                    if (c.Id == id) return c;
            return id.Length == 0 ? new ChoiceItem("", NoneLabel) : new ChoiceItem(id, Labels.Prettify(id) + UnknownSuffix, true);
        }

        /// <summary>
        /// A door is automatic exactly when it has a rule.
        /// All rules None = off, and the Duplicants the mod changed go back to Default Access.
        /// </summary>
        public static bool IsActive(IRuleSettings s, RuleCategories categories) =>
            s != null && Rules(s, categories).HasAnyRule;

        /// <summary>Attribute dropdown. None also resets the minimum to 0. Returns true if the minimum changed.</summary>
        public static bool SelectAttribute(IRuleSettings s, ChoiceItem c)
        {
            if (!Usable(s, c)) return false;
            bool reset = c.IsNone && s.MinValue != 0f;
            if (s.MinAttribute == c.Id && !reset) return false; // same choice again: no change, no re-evaluation
            s.MinAttribute = c.Id;
            if (reset) s.MinValue = 0f;
            s.MarkChanged();
            return reset;
        }

        /// <summary>Min field, on end of edit. Valid text sets the value; invalid text keeps the old one.
        /// Returns the text the field must show (the normalised value).</summary>
        public static string CommitMinText(IRuleSettings s, string text)
        {
            if (s == null) return NumberInput.Format(0f);
            if (NumberInput.TryParseMinimum(text, out var v) && v != s.MinValue)
            {
                s.MinValue = v;
                s.MarkChanged();
            }
            return NumberInput.Format(s.MinValue);
        }

        public static void SelectRequiredTrait(IRuleSettings s, ChoiceItem c)
        {
            if (!Usable(s, c) || s.RequiredTrait == c.Id) return; // same choice again: no change
            s.RequiredTrait = c.Id;
            s.MarkChanged();
        }

        public static void SelectForbiddenTrait(IRuleSettings s, ChoiceItem c)
        {
            if (!Usable(s, c) || s.ForbiddenTrait == c.Id) return;
            s.ForbiddenTrait = c.Id;
            s.MarkChanged();
        }

        public static void SelectSkill(IRuleSettings s, ChoiceItem c)
        {
            if (!Usable(s, c) || s.RequiredSkill == c.Id) return;
            s.RequiredSkill = c.Id;
            s.MarkChanged();
        }

        /// <summary>The rules of a door as they apply: Options filter and Invert checkboxes included.</summary>
        public static RuleSet Rules(IRuleSettings s, RuleCategories categories) =>
            s == null ? new RuleSet("", 0f, "", "", "") // not default(RuleSet): its strings would be null
            : categories.Filter(new RuleSet(s.MinAttribute, s.MinValue, s.RequiredTrait, s.ForbiddenTrait, s.RequiredSkill, s.Invert));

        /// <summary>One rule's "Invert" checkbox. Only that rule's bit changes. Returns true if it changed.</summary>
        public static bool SetInvert(IRuleSettings s, RuleInvert rule, bool on)
        {
            if (s == null || !IsSingleRule(rule)) return false;
            var now = s.Invert & RuleInvert.All;
            var next = on ? now | rule : now & ~rule;
            if (next == s.Invert) return false; // same state again: no change, no re-evaluation
            s.Invert = next;
            s.MarkChanged();
            return true;
        }

        public static bool IsInverted(IRuleSettings s, RuleInvert rule) => s != null && IsSingleRule(rule) && (s.Invert & rule) != 0;

        private static bool IsSingleRule(RuleInvert r) =>
            r == RuleInvert.Attribute || r == RuleInvert.RequiredTrait || r == RuleInvert.ForbiddenTrait || r == RuleInvert.Skill;

        /// <summary>"Rules override door default" checkbox. Returns true if it changed.</summary>
        public static bool SetOverrideDefault(IRuleSettings s, bool value)
        {
            if (s == null || s.OverrideDefault == value) return false;
            s.OverrideDefault = value;
            s.MarkChanged();
            return true;
        }

        /// <summary>
        /// The game's Copy Settings tool: the target door gets exactly the source door's
        /// rules, including "None" (copying a normal door onto a ruled door turns its rules off). Returns true if
        /// anything changed. The game layer also copies the record of mod-written permissions, because the game's
        /// AccessControl copies the per-Duplicant permissions themselves.
        /// </summary>
        public static bool CopyRules(IRuleSettings target, IRuleSettings source)
        {
            if (target == null || source == null || ReferenceEquals(target, source)) return false;
            bool changed = target.MinAttribute != (source.MinAttribute ?? "") || target.MinValue != source.MinValue
                || target.RequiredTrait != (source.RequiredTrait ?? "") || target.ForbiddenTrait != (source.ForbiddenTrait ?? "")
                || target.RequiredSkill != (source.RequiredSkill ?? "") || target.OverrideDefault != source.OverrideDefault
                || target.Invert != (source.Invert & RuleInvert.All);
            if (!changed) return false;
            target.MinAttribute = source.MinAttribute ?? "";
            target.MinValue = NumberInput.TryParseMinimum(NumberInput.Format(source.MinValue), out var v) ? v : 0f; // never copy NaN/huge
            target.RequiredTrait = source.RequiredTrait ?? "";
            target.ForbiddenTrait = source.ForbiddenTrait ?? "";
            target.RequiredSkill = source.RequiredSkill ?? "";
            target.OverrideDefault = source.OverrideDefault;
            target.Invert = source.Invert & RuleInvert.All;
            target.MarkChanged();
            return true;
        }

        // null settings, null entry or the "(?)" stand-in for a missing saved id: change nothing.
        private static bool Usable(IRuleSettings s, ChoiceItem c) => s != null && c != null && !c.Unknown;
    }
}
