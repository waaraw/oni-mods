using System.Collections.Generic;

namespace MovableWindowsCore
{
    /// <summary>One UI object on the way from the clicked element up to its canvas.</summary>
    public struct NodeInfo
    {
        /// <summary>The object is a game screen (KScreen).</summary>
        public bool IsScreen;
        /// <summary>It covers (almost) the whole screen: a backdrop or container, not a window.</summary>
        public bool FullScreen;
        /// <summary>Its parent's layout group sets its position: moving it would be undone at once.</summary>
        public bool LayoutControlled;
        /// <summary>The canvas itself, or part of a world-space canvas (labels over buildings).</summary>
        public bool CanvasOrWorld;

        public NodeInfo(bool isScreen, bool fullScreen, bool layoutControlled, bool canvasOrWorld)
        {
            IsScreen = isScreen; FullScreen = fullScreen; LayoutControlled = layoutControlled; CanvasOrWorld = canvasOrWorld;
        }
    }

    /// <summary>Decides which window a top-bar drag moves.</summary>
    public static class TargetPicker
    {
        /// <summary>Share of the screen in BOTH directions from which an object counts as full-screen.</summary>
        public const float FullScreenShare = 0.9f;

        public static bool IsFullScreen(float width, float height, float screenW, float screenH) =>
            screenW > 0f && screenH > 0f && width >= screenW * FullScreenShare && height >= screenH * FullScreenShare;

        /// <summary>
        /// <paramref name="chain"/> runs from the clicked element (index 0) up to the canvas. Returns the index of
        /// the object to move, or -1: only things inside a game screen move; the pick is the outermost object up to
        /// the outermost screen that is not full-screen, not placed by a layout group and not a canvas. So a click
        /// anywhere on a window moves the whole window, and a full-screen backdrop moves the panel on it.
        /// </summary>
        public static int Pick(IReadOnlyList<NodeInfo> chain)
        {
            if (chain == null) return -1;
            int outer = -1;
            for (int i = 0; i < chain.Count; i++)
            {
                if (chain[i].CanvasOrWorld) break; // the canvas and anything above it; world-space UI never moves
                if (chain[i].IsScreen) outer = i;
            }
            if (outer < 0) return -1;
            int best = -1;
            for (int i = 0; i <= outer; i++)
            {
                var n = chain[i];
                if (!n.FullScreen && !n.LayoutControlled) best = i;
            }
            return best;
        }
    }
}
