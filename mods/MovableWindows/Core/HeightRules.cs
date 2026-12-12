using System;

namespace MovableWindowsCore
{
    /// <summary>Heights of the allowed windows: a fixed height in screen pixels (Options) and staying on screen.</summary>
    public static class HeightRules
    {
        /// <summary>
        /// The extra height (window units) that makes the window <paramref name="targetPixels"/> tall on screen.
        /// <paramref name="rectHeight"/> is its height now, while <paramref name="shownExtra"/> is shown. False when
        /// no height is set (0 or less) or a value is unusable: then the window is left as it is.
        /// </summary>
        public static bool TryExtraForPixels(float targetPixels, float pixelsPerUnit, float rectHeight, float shownExtra, out float extra)
        {
            extra = 0f;
            if (!Finite(targetPixels) || targetPixels <= 0f) return false;
            if (!Finite(pixelsPerUnit) || pixelsPerUnit < 0.0001f) return false;
            if (!Finite(rectHeight) || rectHeight < 1f || !Finite(shownExtra)) return false;
            extra = targetPixels / pixelsPerUnit - (rectHeight - shownExtra);
            return Finite(extra);
        }

        /// <summary>
        /// A taller window stops at the bottom of the screen: its extra height is at most what is shown now plus the
        /// room left below it (window units). Never changes a smaller-than-normal window, never goes below normal.
        /// </summary>
        public static float LimitToScreen(float extra, float shownExtra, float roomBelow)
        {
            if (!Finite(extra) || extra <= 0f) return extra;
            if (!Finite(roomBelow) || !Finite(shownExtra)) return extra;
            return Math.Max(0f, Math.Min(extra, shownExtra + roomBelow));
        }

        private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    }
}

namespace MovableWindowsCore
{
    /// <summary>Keeping a window inside the screen.</summary>
    public static class OnScreen
    {
        /// <summary>
        /// How far to move the span [low, high] so it lies inside [screenLow, screenHigh]. A span larger than the
        /// screen keeps its high end (top bar) inside when <paramref name="keepHigh"/>, else its low end (left edge).
        /// 0 when anything is unusable.
        /// </summary>
        public static float Shift(float low, float high, float screenLow, float screenHigh, bool keepHigh)
        {
            if (!Finite(low) || !Finite(high) || !Finite(screenLow) || !Finite(screenHigh)) return 0f;
            if (screenHigh <= screenLow || high < low) return 0f;
            if (high - low >= screenHigh - screenLow) return keepHigh ? screenHigh - high : screenLow - low;
            if (low < screenLow) return screenLow - low;
            if (high > screenHigh) return screenHigh - high;
            return 0f;
        }

        private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    }
}

namespace MovableWindowsCore
{
    /// <summary>A window's own scale set in Options, replacing the game's Interface Scale for that window.</summary>
    public static class ScaleRules
    {
        /// <summary>
        /// The window's scale that shows it at <paramref name="percent"/> while the game's UI is at
        /// <paramref name="gameUiScale"/> (1 = 100 %). False when no scale is set (0 or less).
        /// </summary>
        public static bool TryWindowScale(int percent, float gameUiScale, out float scale)
        {
            scale = 1f;
            if (percent <= 0) return false;
            if (float.IsNaN(gameUiScale) || float.IsInfinity(gameUiScale) || gameUiScale < 0.01f) gameUiScale = 1f;
            scale = Math.Max(LayoutRecord.MinScale, Math.Min(LayoutRecord.MaxScale, percent / 100f / gameUiScale));
            return true;
        }
    }
}
