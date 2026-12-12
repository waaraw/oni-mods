using System;

namespace MovableWindowsCore
{
    /// <summary>A 2D value without any game or Unity reference.</summary>
    public readonly struct V2 : IEquatable<V2>
    {
        public readonly float X, Y;
        public V2(float x, float y) { X = x; Y = y; }
        public static readonly V2 Zero = new V2(0f, 0f);
        public static V2 operator +(V2 a, V2 b) => new V2(a.X + b.X, a.Y + b.Y);
        public static V2 operator -(V2 a, V2 b) => new V2(a.X - b.X, a.Y - b.Y);
        public bool IsFinite => Finite(X) && Finite(Y);
        public bool Equals(V2 o) => X == o.X && Y == o.Y;
        public override bool Equals(object obj) => obj is V2 o && Equals(o);
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Y.GetHashCode();
        public override string ToString() => "(" + X + ", " + Y + ")";
        internal static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    }

    /// <summary>
    /// What the player changed on one window, relative to where and how big the game puts it:
    /// offset (Dx, Dy), extra size (Dw, Dh) in the window's own units, and a scale factor.
    /// Relative values survive the game moving or rebuilding the window.
    /// </summary>
    public readonly struct LayoutRecord : IEquatable<LayoutRecord>
    {
        public const float MinScale = 0.4f, MaxScale = 3f;
        /// <summary>Largest offset or size change kept; anything bigger is corrupt data.</summary>
        public const float MaxDelta = 100000f;

        public readonly float Dx, Dy, Dw, Dh, Scale;

        public LayoutRecord(float dx, float dy, float dw, float dh, float scale)
        {
            Dx = dx; Dy = dy; Dw = dw; Dh = dh; Scale = scale;
        }

        public static readonly LayoutRecord Identity = new LayoutRecord(0f, 0f, 0f, 0f, 1f);

        public bool IsIdentity => Dx == 0f && Dy == 0f && Dw == 0f && Dh == 0f && Scale == 1f;

        /// <summary>Finite, scale within limits, deltas within limits.</summary>
        public bool IsValid =>
            Ok(Dx) && Ok(Dy) && Ok(Dw) && Ok(Dh) && V2.Finite(Scale) && Scale >= MinScale && Scale <= MaxScale;

        private static bool Ok(float f) => V2.Finite(f) && Math.Abs(f) <= MaxDelta;

        public LayoutRecord WithOffset(float dx, float dy) => new LayoutRecord(dx, dy, Dw, Dh, Scale);
        public LayoutRecord WithSize(float dw, float dh) => new LayoutRecord(Dx, Dy, dw, dh, Scale);
        public LayoutRecord WithScale(float s) => new LayoutRecord(Dx, Dy, Dw, Dh, s);

        public bool Equals(LayoutRecord o) => Dx == o.Dx && Dy == o.Dy && Dw == o.Dw && Dh == o.Dh && Scale == o.Scale;
        public override bool Equals(object obj) => obj is LayoutRecord o && Equals(o);
        public override int GetHashCode() => Dx.GetHashCode() ^ Dy.GetHashCode() * 3 ^ Dw.GetHashCode() * 7 ^ Dh.GetHashCode() * 13 ^ Scale.GetHashCode() * 17;
        public override string ToString() => "move " + Dx + "," + Dy + " size " + Dw + "," + Dh + " scale " + Scale;
    }
}
