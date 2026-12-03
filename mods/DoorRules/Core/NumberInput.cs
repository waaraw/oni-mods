using System;
using System.Globalization;

namespace DoorRulesCore
{
    /// <summary>Parses the panel's "Minimum value" text field.</summary>
    public static class NumberInput
    {
        private const float Limit = 1e6f; // no attribute gets near this; rejects typos like 1e30

        /// <summary>
        /// Accepts "1.5" and "1,5" (decimal comma, used in many languages), spaces, a leading sign.
        /// Rejects empty text, NaN, Infinity, thousands separators and values beyond +-1e6.
        /// On false the caller keeps the previous value.
        /// </summary>
        public static bool TryParseMinimum(string text, out float value)
        {
            value = 0f;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim().Replace(" ", "").Replace('−', '-'); // U+2212 minus sign
            int commas = Count(t, ','), dots = Count(t, '.');
            if (commas + dots > 1) return false;          // "1,000.5" / "1.2.3": ambiguous, reject
            if (commas == 1) t = t.Replace(',', '.');
            if (!float.TryParse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                                CultureInfo.InvariantCulture, out var v)) return false;
            if (float.IsNaN(v) || float.IsInfinity(v) || Math.Abs(v) > Limit) return false;
            value = v;
            return true;
        }

        public static string Format(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private static int Count(string s, char c)
        {
            int n = 0;
            foreach (var ch in s) if (ch == c) n++;
            return n;
        }
    }
}
