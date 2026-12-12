using System;

namespace MovableWindowsCore
{
    /// <summary>
    /// How a resized table screen (Vitals, Consumables, Priorities) fills its height. Its row list has a fixed
    /// preferred height, so a taller window would leave an empty area below it. Making the list flexible lets the
    /// game's own layout give it all the window's spare height, whatever the game's numbers are at the time.
    /// </summary>
    public static class TableFill
    {
        /// <summary>Flexible height of the row list: at least 1 while the window is resized, else the game's value.</summary>
        /// <summary>The game's widest horizontal scroller in a table row (TableRow.RefreshScrollers).</summary>
        public const float GameScrollerCap = 768f;

        /// <summary>
        /// Width of a row's horizontal scroller in Consumables: wide enough to show every column (the game stops at
        /// 768 and scrolls), but no wider than <paramref name="room"/> (what still fits on screen). Never below the
        /// game's own width.
        /// </summary>
        public static float ScrollerWidth(float contentWidth, float room)
        {
            if (float.IsNaN(contentWidth) || float.IsInfinity(contentWidth)) return GameScrollerCap;
            float game = Math.Min(GameScrollerCap, contentWidth);
            if (float.IsNaN(room) || float.IsInfinity(room)) return game;
            return Math.Max(game, Math.Min(contentWidth, room));
        }

        /// <summary>A scroller moves sideways only while some of its columns are hidden (half a unit of slack).</summary>
        public static bool ScrollsSideways(float contentWidth, float width)
        {
            if (float.IsNaN(contentWidth) || float.IsInfinity(contentWidth) || float.IsNaN(width) || float.IsInfinity(width)) return true;
            return contentWidth > width + 0.5f;
        }

        public static float ListFlexible(float gameFlexible, bool resized)
        {
            if (!resized) return gameFlexible;
            if (float.IsNaN(gameFlexible) || float.IsInfinity(gameFlexible)) return 1f;
            return Math.Max(1f, gameFlexible);
        }
    }
}
