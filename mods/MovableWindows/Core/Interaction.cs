using System;

namespace MovableWindowsCore
{
    /// <summary>
    /// How the mouse starts a gesture. No key: a drag from a window's top bar moves it. Alt + left-drag resizes it
    /// (the size follows the mouse), Alt + right-drag scales it.
    /// </summary>
    public static class Interaction
    {
        /// <summary>Mouse buttons as Unity's PointerEventData.InputButton numbers them.</summary>
        public const int Left = 0, Right = 1, Middle = 2;
        /// <summary>Height of the "top bar" strip at UI scale 1 (about ONI's pink title bars).</summary>
        public const float TopBarHeight = 32f;
        /// <summary>Mouse travel before a press on the top bar becomes a move (a plain click never nudges a window).</summary>
        public const float MoveThreshold = 5f;

        /// <summary>The gesture an Alt-drag starts: left button resizes, right button scales; others do nothing.</summary>
        public static Gesture AltGesture(int button) =>
            button == Left ? Gesture.Stretch : button == Right ? Gesture.Scale : Gesture.None;

        /// <summary>A length at UI scale 1 in screen pixels. Unknown or broken scales count as 1.</summary>
        public static float Scaled(float length, float uiScale) =>
            V2.Finite(uiScale) && uiScale > 0f && uiScale < 20f ? length * uiScale : length;

        /// <summary>True if the pointer is in the top strip of a screen rectangle (y-up): inside horizontally, within
        /// <paramref name="strip"/> pixels of the top edge (the whole window if it is lower than that).</summary>
        public static bool InTopBar(V2 pointer, float xMin, float yMin, float xMax, float yMax, float strip)
        {
            if (!pointer.IsFinite || !V2.Finite(xMin) || !V2.Finite(yMin) || !V2.Finite(xMax) || !V2.Finite(yMax)
                || !V2.Finite(strip) || strip <= 0f || xMax < xMin || yMax < yMin) return false;
            float h = Math.Min(strip, yMax - yMin);
            return pointer.X >= xMin && pointer.X <= xMax && pointer.Y <= yMax && pointer.Y >= yMax - h;
        }

        /// <summary>
        /// A left press starts a move only on the top bar, not on anything the player can click or drag there
        /// (close button, toggle, slider, text field, list), not on the mod's own overlay, and not while Alt is held
        /// (Alt is for resizing and scaling).
        /// </summary>
        public static bool StartsMove(int button, bool inTopBar, bool onInteractive, bool onOwnUi, bool altHeld) =>
            button == Left && inTopBar && !onInteractive && !onOwnUi && !altHeld;

        /// <summary>The press has turned into a drag (strictly more than <see cref="MoveThreshold"/> pixels).</summary>
        public static bool PastThreshold(V2 press, V2 now)
        {
            if (!press.IsFinite || !now.IsFinite) return false;
            float dx = now.X - press.X, dy = now.Y - press.Y;
            return dx * dx + dy * dy > MoveThreshold * MoveThreshold;
        }

    }

    /// <summary>
    /// Window size versus content size. Bigger than the game made it: the window itself grows (layouts that can,
    /// fill the space). Smaller: the contents keep their size and the window shows a scrolled part of them.
    /// Each direction on its own.
    /// </summary>
    public static class Resize
    {
        /// <summary>The window is smaller than its contents in at least one direction: it needs a scroll view.</summary>
        public static bool NeedsScrolling(LayoutRecord r) => r.Dw < 0f || r.Dh < 0f;

        public static bool ScrollsHorizontally(LayoutRecord r) => r.Dw < 0f;
        public static bool ScrollsVertically(LayoutRecord r) => r.Dh < 0f;

        /// <summary>Size of the contents inside a scroll view: their natural size plus any growth (never shrunk).</summary>
        public static V2 ContentSize(V2 natural, LayoutRecord r) =>
            new V2(natural.X + Math.Max(0f, r.Dw), natural.Y + Math.Max(0f, r.Dh));

        /// <summary>
        /// A window without the mod's scroll view is never smaller than its layout's minimum size: below that the
        /// contents spill out of the frame. Only the extra size is raised; position and scale are kept. Unknown
        /// (non-finite or negative) minimums leave the record as it is.
        /// </summary>
        public static LayoutRecord FloorAtLayoutMin(LayoutRecord r, V2 baseSize, V2 layoutMin)
        {
            float dw = r.Dw, dh = r.Dh;
            if (Known(layoutMin.X) && Known(baseSize.X)) dw = Math.Max(dw, layoutMin.X - baseSize.X);
            if (Known(layoutMin.Y) && Known(baseSize.Y)) dh = Math.Max(dh, layoutMin.Y - baseSize.Y);
            return dw == r.Dw && dh == r.Dh ? r : r.WithSize(dw, dh);
        }

        /// <summary>The game has laid the window out: its size reaches its layout's minimum (0.5 rounding allowed).</summary>
        public static bool LaidOut(V2 rectSize, V2 layoutMin) =>
            Known(rectSize.X) && Known(rectSize.Y) && rectSize.X >= 1f && rectSize.Y >= 1f &&
            (!Known(layoutMin.X) || rectSize.X >= layoutMin.X - 0.5f) &&
            (!Known(layoutMin.Y) || rectSize.Y >= layoutMin.Y - 0.5f);

        private static bool Known(float f) => !float.IsNaN(f) && !float.IsInfinity(f) && f >= 0f;

        /// <summary>
        /// The contents' natural size, from the window's current size minus the extra size the mod applied. Never
        /// below 1 (a broken value must not make the contents vanish); unknown values give the current size.
        /// </summary>
        public static V2 NaturalSize(V2 currentRectSize, V2 currentSizeDelta, V2 baseSizeDelta)
        {
            if (!currentRectSize.IsFinite) return new V2(1f, 1f);
            if (!currentSizeDelta.IsFinite || !baseSizeDelta.IsFinite) return Floor(currentRectSize);
            return Floor(new V2(currentRectSize.X - (currentSizeDelta.X - baseSizeDelta.X),
                                currentRectSize.Y - (currentSizeDelta.Y - baseSizeDelta.Y)));
        }

        private static V2 Floor(V2 v) => new V2(v.X < 1f ? 1f : v.X, v.Y < 1f ? 1f : v.Y);
    }
}
