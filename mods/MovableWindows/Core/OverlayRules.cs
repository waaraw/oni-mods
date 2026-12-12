namespace MovableWindowsCore
{
    /// <summary>When the invisible Alt overlay takes the mouse, and what it shows.</summary>
    public static class OverlayRules
    {
        /// <summary>
        /// Alt is held. AltGr (typing @, {, € on many keyboards) reaches Windows programs as Left Ctrl + Right Alt
        /// and is not Alt here, so typing in a text field never switches the overlay on.
        /// </summary>
        public static bool ModifierHeld(bool leftAlt, bool rightAlt, bool leftCtrl) => leftAlt || (rightAlt && !leftCtrl);

        /// <summary>
        /// The overlay is on while Alt is held in the focused game window, and stays on until a drag that began
        /// with Alt ends (letting go of Alt mid-drag does not drop the window into the game's UI).
        /// </summary>
        public static bool Active(bool modifierHeld, bool appFocused, bool dragging) => dragging || (modifierHeld && appFocused);

        /// <summary>The outline around the window under the mouse: only with the option on and a movable window found.</summary>
        public static bool ShowOutline(bool optionOn, bool overlayActive, bool hasTarget) => optionOn && overlayActive && hasTarget;
    }
}
