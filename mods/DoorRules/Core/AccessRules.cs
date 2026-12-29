using System;

namespace DoorRulesCore
{
    public enum Decision { Unknown = -1, Deny = 0, Allow = 1 }

    /// <summary>What the rules need to know about one Duplicant. Implemented by the game layer.</summary>
    public interface IDupeFacts
    {
        /// <summary>Permanent attribute value. NaN = could not be computed; -infinity = no such attribute.</summary>
        float Attribute(string id);
        /// <summary>null = the Duplicant has no trait list.</summary>
        bool? HasTrait(string id);
        /// <summary>null = the Duplicant has no skill resume.</summary>
        bool? HasMasteredSkill(string id);
    }

    /// <summary>
    /// The "Invert" checkbox of each rule. Saved as an int: values never change, new ones are appended.
    /// An inverted rule passes exactly the Duplicants the normal rule fails (an unreadable attribute stays Unknown).
    /// </summary>
    [Flags]
    public enum RuleInvert
    {
        None = 0,
        Attribute = 1,
        RequiredTrait = 2,
        ForbiddenTrait = 4,
        Skill = 8,
        All = Attribute | RequiredTrait | ForbiddenTrait | Skill,
    }

    /// <summary>One door's rule settings. Empty string = that rule is off.</summary>
    public readonly struct RuleSet
    {
        public readonly string MinAttribute;
        public readonly float MinValue;
        public readonly string RequiredTrait;
        public readonly string ForbiddenTrait;
        public readonly string RequiredSkill;
        /// <summary>Which rules are inverted. Unknown bits (from bad save data) are dropped.</summary>
        public readonly RuleInvert Invert;

        public RuleSet(string minAttribute, float minValue, string requiredTrait, string forbiddenTrait, string requiredSkill,
            RuleInvert invert = RuleInvert.None)
        {
            MinAttribute = minAttribute ?? "";
            MinValue = minValue;
            RequiredTrait = requiredTrait ?? "";
            ForbiddenTrait = forbiddenTrait ?? "";
            RequiredSkill = requiredSkill ?? "";
            Invert = invert & RuleInvert.All;
        }

        public bool Inverted(RuleInvert rule) => (Invert & rule) != 0;

        public bool HasAnyRule =>
            MinAttribute.Length > 0 || RequiredTrait.Length > 0 || ForbiddenTrait.Length > 0 || RequiredSkill.Length > 0;
    }

    /// <summary>
    /// The access decision. Unknown means "leave this Duplicant's permission unchanged" (fail safe):
    /// an error must never lock a Duplicant out or let one in.
    /// </summary>
    public static class AccessRules
    {
        public static Decision Decide(in RuleSet rules, int overrideMode, IDupeFacts dupe)
        {
            switch (OverrideMode.Normalize(overrideMode))
            {
                case OverrideMode.AlwaysAllow: return Decision.Allow;
                case OverrideMode.AlwaysBlock: return Decision.Deny;
            }
            if (dupe == null) return Decision.Unknown;

            if (rules.MinAttribute.Length > 0)
            {
                float v = dupe.Attribute(rules.MinAttribute);
                if (float.IsNaN(v)) return Decision.Unknown;
                // inverted: below the minimum passes (a missing attribute, -infinity, is below every minimum)
                if ((v >= rules.MinValue) == rules.Inverted(RuleInvert.Attribute)) return Decision.Deny;
            }
            // No trait list / no resume = does not have it, inverted or not.
            if (rules.RequiredTrait.Length > 0
                && (dupe.HasTrait(rules.RequiredTrait) == true) == rules.Inverted(RuleInvert.RequiredTrait)) return Decision.Deny;
            if (rules.ForbiddenTrait.Length > 0
                && (dupe.HasTrait(rules.ForbiddenTrait) == true) != rules.Inverted(RuleInvert.ForbiddenTrait)) return Decision.Deny;
            if (rules.RequiredSkill.Length > 0
                && (dupe.HasMasteredSkill(rules.RequiredSkill) == true) == rules.Inverted(RuleInvert.Skill)) return Decision.Deny;
            return Decision.Allow;
        }
    }

    /// <summary>
    /// Pauses a door after repeated failing passes so a persistent error is not retried every second.
    /// </summary>
    public sealed class FaultTracker
    {
        public const int DefaultMaxFailedPasses = 5;
        private readonly int maxFailedPasses;
        public int FailedPasses { get; private set; }
        public bool Faulted { get; private set; }

        public FaultTracker(int maxFailedPasses = DefaultMaxFailedPasses) =>
            this.maxFailedPasses = Math.Max(1, maxFailedPasses);

        /// <summary>Records one evaluation pass. Returns true when this pass made the door faulted.</summary>
        public bool RecordPass(int errors)
        {
            if (Faulted) return false;
            if (errors <= 0) { FailedPasses = 0; return false; }
            if (++FailedPasses < maxFailedPasses) return false;
            Faulted = true;
            return true;
        }

        public void Reset() { Faulted = false; FailedPasses = 0; }
    }
}
