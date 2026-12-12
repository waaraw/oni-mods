using System;

namespace MovableWindowsCore
{
    public enum Gesture { None, Move, Stretch, Scale }

    /// <summary>
    /// The arithmetic of moving, stretching and scaling a window. Screen space is y-up pixels (Unity convention);
    /// "local" values are in the window's parent units. Every function leaves its input unchanged when given
    /// NaN or nonsense (fail safe: the window stays where it is).
    /// </summary>
    public static class LayoutMath
    {
        /// <summary>No window is resized below this width/height (window units).</summary>
        public const float MinSize = 80f;
        public const float MaxSize = 8000f;
        /// <summary>Pixels of right/up drag that scale a window by a factor e.</summary>
        public const float ScaleSensitivity = 400f;
        /// <summary>Pixels of a window always kept on screen.</summary>
        public const float KeepVisible = 48f;
        /// <summary>Differences below this are rounding, not the game moving the window.</summary>
        public const float Epsilon = 0.01f;

        /// <summary>
        /// Mouse travel since the press, in the window's own units. Uses only the press point and a units-per-pixel
        /// factor fixed when the drag began, never the parent's current position: a parent that shifts when the
        /// window changes size (the game's top-right panels) would otherwise feed the change back into the drag, and
        /// the window would grow on every frame with the mouse standing still. Non-finite input gives no travel.
        /// </summary>
        public static V2 DragDelta(V2 pressScreen, V2 nowScreen, V2 unitsPerPixel)
        {
            float x = (nowScreen.X - pressScreen.X) * unitsPerPixel.X;
            float y = (nowScreen.Y - pressScreen.Y) * unitsPerPixel.Y;
            if (float.IsNaN(x) || float.IsInfinity(x) || float.IsNaN(y) || float.IsInfinity(y)) return new V2(0f, 0f);
            return new V2(x, y);
        }

        /// <summary>Units per screen pixel from two local points measured 100 px apart; 1 when unusable.</summary>
        public static V2 UnitsPerPixel(V2 localAtPress, V2 localAtPressPlus100)
        {
            float x = (localAtPressPlus100.X - localAtPress.X) / 100f;
            float y = (localAtPressPlus100.Y - localAtPress.Y) / 100f;
            return new V2(Usable(x) ? x : 1f, Usable(y) ? y : 1f);
        }

        private static bool Usable(float f) => !float.IsNaN(f) && !float.IsInfinity(f) && f > 0.0001f && f < 10000f;

        public static LayoutRecord Move(LayoutRecord start, V2 localDelta)
        {
            if (!localDelta.IsFinite) return start;
            var r = start.WithOffset(start.Dx + localDelta.X, start.Dy + localDelta.Y);
            return r.IsValid ? r : start;
        }

        /// <summary>
        /// Resize icon (bottom-right): right adds width, down adds height. Negative extra size = smaller than the
        /// contents (they keep their size and get scrollbars, see <see cref="Resize"/>). <paramref name="localDelta"/> is in parent
        /// units, <paramref name="scale"/> the window's total scale, <paramref name="startSize"/> its size (window
        /// units) when the drag began. Never below <see cref="MinSize"/> (a window already smaller is not shrunk).
        /// </summary>
        public static LayoutRecord Stretch(LayoutRecord start, V2 localDelta, float scale, V2 startSize)
        {
            if (!localDelta.IsFinite || !startSize.IsFinite || !V2.Finite(scale) || scale <= 0f) return start;
            float dw = Limit(start.Dw, localDelta.X / scale, startSize.X);
            float dh = Limit(start.Dh, -localDelta.Y / scale, startSize.Y);
            var r = start.WithSize(dw, dh);
            return r.IsValid ? r : start;
        }

        private static float Limit(float startDelta, float change, float startSize)
        {
            float lowest = startDelta + Math.Min(0f, MinSize - startSize);
            float highest = startDelta + Math.Max(0f, MaxSize - startSize);
            float v = startDelta + change;
            return v < lowest ? lowest : v > highest ? highest : v;
        }

        /// <summary>Right/up drag scales up, left/down scales down; kept within the record's scale limits.</summary>
        public static LayoutRecord ScaleBy(LayoutRecord start, V2 screenDelta)
        {
            if (!screenDelta.IsFinite) return start;
            double t = (screenDelta.X + screenDelta.Y) / (double)ScaleSensitivity;
            if (t > 10) t = 10; else if (t < -10) t = -10; // a far drag stops at the limit instead of overflowing to "unknown"
            double f = Math.Exp(t);
            float s = ClampScale((float)(start.Scale * f));
            var r = start.WithScale(s);
            return r.IsValid ? r : start;
        }

        public static float ClampScale(float s)
        {
            if (!V2.Finite(s)) return 1f;
            return s < LayoutRecord.MinScale ? LayoutRecord.MinScale : s > LayoutRecord.MaxScale ? LayoutRecord.MaxScale : s;
        }

        /// <summary>
        /// Where the window goes: base values (the game's) plus the record. Extra size keeps the top-left corner
        /// in place, whatever the window's pivot.
        /// </summary>
        public static void Desired(V2 basePos, V2 baseSize, float baseScale, V2 pivot, LayoutRecord r,
                                   out V2 pos, out V2 size, out float scale)
        {
            scale = baseScale * r.Scale;
            size = new V2(baseSize.X + r.Dw, baseSize.Y + r.Dh);
            pos = new V2(basePos.X + r.Dx + r.Dw * pivot.X * scale, basePos.Y + r.Dy - r.Dh * (1f - pivot.Y) * scale);
        }

        /// <summary>
        /// Screen-pixel shift that keeps a window reachable: its top edge on screen (the title bar) and at least
        /// <see cref="KeepVisible"/> pixels inside horizontally and at the bottom. Zero when already fine or unknown.
        /// </summary>
        public static V2 KeepOnScreen(float xMin, float yMin, float xMax, float yMax, float screenW, float screenH)
        {
            if (!V2.Finite(xMin) || !V2.Finite(yMin) || !V2.Finite(xMax) || !V2.Finite(yMax)
                || !V2.Finite(screenW) || !V2.Finite(screenH) || screenW <= 0f || screenH <= 0f || xMax < xMin || yMax < yMin)
                return V2.Zero;
            float mx = Math.Min(KeepVisible, xMax - xMin), my = Math.Min(KeepVisible, yMax - yMin);
            float cx = 0f, cy = 0f;
            if (xMax < mx) cx = mx - xMax;
            else if (xMin > screenW - mx) cx = screenW - mx - xMin;
            if (yMax > screenH) cy = screenH - yMax;
            else if (yMax < my) cy = my - yMax;
            return new V2(cx, cy);
        }

        public static bool Near(float a, float b) => Math.Abs(a - b) <= Epsilon;
        public static bool Near(V2 a, V2 b) => Near(a.X, b.X) && Near(a.Y, b.Y);
    }

    /// <summary>
    /// Remembers the game's own values for one window so the player's change is applied on top of them, also
    /// after the game moves or resizes the window itself. Each value (position, size, scale) is tracked on its
    /// own: a value that differs from what we wrote was set by the game and becomes the new base.
    /// </summary>
    public sealed class TrackState
    {
        public bool HasBase;
        public V2 BasePos, BaseSize;
        public float BaseScale = 1f;
        public bool HasWritten;
        public V2 WrittenPos, WrittenSize;
        public float WrittenScale = 1f;

        /// <summary>
        /// Computes what to write. Returns false (write nothing) when the window already shows the record, or when
        /// any input is not a number. The out values are only meaningful when true is returned.
        /// </summary>
        public bool Resolve(V2 curPos, V2 curSize, float curScale, V2 pivot, LayoutRecord r,
                            out V2 pos, out V2 size, out float scale)
        {
            pos = curPos; size = curSize; scale = curScale;
            if (!curPos.IsFinite || !curSize.IsFinite || !V2.Finite(curScale) || !pivot.IsFinite || !r.IsValid) return false;
            if (!HasBase || !HasWritten)
            {
                BasePos = curPos; BaseSize = curSize; BaseScale = curScale; HasBase = true;
            }
            else
            {
                if (!LayoutMath.Near(curPos, WrittenPos)) BasePos = curPos;
                if (!LayoutMath.Near(curSize, WrittenSize)) BaseSize = curSize;
                if (!LayoutMath.Near(curScale, WrittenScale)) BaseScale = curScale;
            }
            LayoutMath.Desired(BasePos, BaseSize, BaseScale, pivot, r, out pos, out size, out scale);
            if (!pos.IsFinite || !size.IsFinite || !V2.Finite(scale)) { pos = curPos; size = curSize; scale = curScale; return false; }
            bool change = !LayoutMath.Near(pos, curPos) || !LayoutMath.Near(size, curSize) || !LayoutMath.Near(scale, curScale);
            WrittenPos = change ? pos : curPos;
            WrittenSize = change ? size : curSize;
            WrittenScale = change ? scale : curScale;
            HasWritten = true;
            return change;
        }
    }
}
