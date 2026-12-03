using System;

namespace DoorRulesCore
{
    /// <summary>
    /// Mirrors Klei.AI.AttributeInstance.GetTotalValue:
    ///   t = base + sum(additive); if (sum(multipliers) != 0) t += |t| * sum(multipliers); clamp to bounds.
    /// UIOnly modifiers are skipped by the caller. Allocation-free: a struct accumulator.
    /// </summary>
    public struct AttributeAccumulator
    {
        // Additive modifiers are added onto the base one at a time, in order, exactly like the game,
        // so float rounding matches bit for bit.
        private float total, mult;

        public AttributeAccumulator(float baseValue) { total = baseValue; mult = 0f; }

        public void Add(float value, bool isMultiplier)
        {
            if (isMultiplier) mult += value; else total += value;
        }

        public float Total(float lowerBound = float.NegativeInfinity, float upperBound = float.PositiveInfinity)
        {
            float t = total;
            if (mult != 0f) t += Math.Abs(t) * mult;
            if (t < lowerBound) return lowerBound;
            if (t > upperBound) return upperBound;
            return t;
        }
    }

    /// <summary>
    /// Matches an attribute modifier against one from a timed effect. Effects can hand out copies of their
    /// modifiers, so equal content counts as the same modifier, not only the same object.
    /// </summary>
    public static class ModifierMatch
    {
        public static bool Same(string attrA, float valueA, bool multA, string descA,
                                string attrB, float valueB, bool multB, string descB) =>
            attrA == attrB && valueA.Equals(valueB) && multA == multB && descA == descB;
    }
}
