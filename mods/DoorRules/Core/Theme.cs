using System;
using System.Globalization;

namespace DoorRulesCore
{
    /// <summary>Colour without Unity types, 0..1 channels.</summary>
    public readonly struct Rgba : IEquatable<Rgba>
    {
        public readonly float R, G, B, A;
        public Rgba(float r, float g, float b, float a = 1f) { R = r; G = g; B = b; A = a; }

        public static Rgba FromHex(string hex)
        {
            if (hex == null) throw new ArgumentNullException(nameof(hex));
            string h = hex.TrimStart('#');
            if (h.Length != 6 && h.Length != 8) throw new FormatException("hex colour must be RRGGBB or RRGGBBAA: " + hex);
            float C(int i) => int.Parse(h.Substring(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255f;
            return new Rgba(C(0), C(2), C(4), h.Length == 8 ? C(6) : 1f);
        }

        public bool Equals(Rgba o) => R.Equals(o.R) && G.Equals(o.G) && B.Equals(o.B) && A.Equals(o.A);
        public override bool Equals(object obj) => obj is Rgba o && Equals(o);
        public override int GetHashCode() => (R, G, B, A).GetHashCode();
        public override string ToString() => Theme.Hex(this);
    }

    /// <summary>Colour helpers for the panel theme.</summary>
    public static class Theme
    {
        public static Rgba White => new Rgba(1f, 1f, 1f);
        public static Rgba NearBlack => new Rgba(0.08f, 0.08f, 0.1f);

        /// <summary>A sampled colour is usable if finite, in range and mostly opaque (a see-through panel is not a panel colour).</summary>
        public static bool IsUsable(Rgba c) =>
            Ok(c.R) && Ok(c.G) && Ok(c.B) && Ok(c.A) && c.A >= 0.5f;

        public static Rgba Opaque(Rgba c) => new Rgba(Clamp01(c.R), Clamp01(c.G), Clamp01(c.B), 1f);

        /// <summary>WCAG relative luminance.</summary>
        public static float Luminance(Rgba c) => 0.2126f * Lin(c.R) + 0.7152f * Lin(c.G) + 0.0722f * Lin(c.B);

        /// <summary>WCAG contrast ratio, 1..21.</summary>
        public static float Contrast(Rgba a, Rgba b)
        {
            float la = Luminance(a), lb = Luminance(b);
            return (Math.Max(la, lb) + 0.05f) / (Math.Min(la, lb) + 0.05f);
        }

        /// <summary>White or near-black, whichever reads better on the background.</summary>
        public static Rgba ReadableText(Rgba bg) =>
            Contrast(White, bg) >= Contrast(NearBlack, bg) ? White : NearBlack;

        /// <summary>amount in -1..1: positive mixes towards white, negative towards black. Alpha kept.</summary>
        public static Rgba Shade(Rgba c, float amount)
        {
            amount = Math.Max(-1f, Math.Min(1f, amount));
            float t = Math.Abs(amount), target = amount >= 0 ? 1f : 0f;
            return new Rgba(c.R + (target - c.R) * t, c.G + (target - c.G) * t, c.B + (target - c.B) * t, c.A);
        }

        /// <summary>Linear mix: t=0 gives a, t=1 gives b.</summary>
        public static Rgba Mix(Rgba a, Rgba b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return new Rgba(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);
        }

        /// <summary>Secondary text: the text colour faded towards the background, as far as 4.5:1 contrast allows.</summary>
        public static Rgba Muted(Rgba text, Rgba bg)
        {
            for (float t = 0.4f; t > 0.001f; t -= 0.05f)
            {
                var m = Mix(text, bg, t);
                if (Contrast(m, bg) >= 4.5f) return Opaque(m);
            }
            return Opaque(text);
        }

        public static string Hex(Rgba c)
        {
            int B8(float f) => (int)Math.Round(Clamp01(f) * 255f);
            return "#" + B8(c.R).ToString("X2") + B8(c.G).ToString("X2") + B8(c.B).ToString("X2")
                   + (c.A < 1f ? B8(c.A).ToString("X2") : "");
        }

        private static bool Ok(float f) => !float.IsNaN(f) && !float.IsInfinity(f) && f >= 0f && f <= 1f;
        private static float Clamp01(float f) => float.IsNaN(f) ? 0f : Math.Max(0f, Math.Min(1f, f));
        private static float Lin(float c) { c = Clamp01(c); return c <= 0.03928f ? c / 12.92f : (float)Math.Pow((c + 0.055f) / 1.055f, 2.4f); }
    }

    /// <summary>All colours the panel uses.</summary>
    public sealed class ThemePalette
    {
        public Rgba Panel, Header, Section, Field, Button, ButtonHover, ButtonPressed, Text, ButtonText, MutedText;        // Extra parts of the ONI look.
        public Rgba HeaderText, HeaderEdge, ButtonEdge, FieldBorder, Accent, Allow, AllowText, Block, BlockText;

        /// <summary>
        /// ONI dialog colours: maroon title/section bars, white body, slate buttons; hover = the game's
        /// colorstyle_button hover.
        /// </summary>
        public static ThemePalette Oni
        {
            get
            {
                var t = new ThemePalette
                {
                    Panel = Rgba.FromHex("#FFFFFF"),
                    Header = Rgba.FromHex("#874566"),        // "Options" / "Timer" bars
                    HeaderEdge = Rgba.FromHex("#482536"),    // dark line under a bar
                    HeaderText = Rgba.FromHex("#FFFFFF"),
                    Section = Rgba.FromHex("#FFFFFF"),
                    Field = Rgba.FromHex("#F4F4F4"),         // number field
                    FieldBorder = Rgba.FromHex("#262B3C"),   // slider track / field edge
                    Button = Rgba.FromHex("#3E4357"),        // "Mode" / "Reset Timer"
                    ButtonHover = Rgba.FromHex("#585F7C"),
                    ButtonPressed = Rgba.FromHex("#2A2D3B"),
                    ButtonEdge = Rgba.FromHex("#0C0C11"),
                    ButtonText = Rgba.FromHex("#FFFFFF"),
                    Text = Rgba.FromHex("#1E1E1E"),
                    Accent = Rgba.FromHex("#A5497B"),        // slider handle
                    Allow = Rgba.FromHex("#57B95E"),         // timer ring green
                    Block = Rgba.FromHex("#B83A3A"),
                };
                t.MutedText = Theme.Muted(t.Text, t.Panel);
                t.AllowText = Theme.ReadableText(t.Allow);
                t.BlockText = Theme.ReadableText(t.Block);
                return t;
            }
        }

        public static ThemePalette Default => Oni;
    }
}
