using System;
using System.Collections.Generic;

namespace MovableWindowsCore
{
    /// <summary>
    /// The only screens the mod touches: the management tables Vitals, Consumables, Priorities, and Schedule
    /// (class names verified in ManagementMenu.cs). Every other UI element keeps the game's behaviour.
    /// </summary>
    public static class ScreenFilter
    {
        private static readonly HashSet<string> Allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "VitalsTableScreen",
            "ConsumablesTableScreen",
            "JobsTableScreen",   // the Priorities screen
            "ScheduleScreen",
            // Attributes (Steam mod "Attribute Info Screen") is not here: its window (UnityAttributeInfoScreen) moves
            // and resizes itself, and its AttributeInfoScreen is a hidden helper inside it. Two mods would fight.
        };

        public static bool IsAllowed(string screenTypeName) => screenTypeName != null && Allowed.Contains(screenTypeName);

        public static int Count => Allowed.Count;

        /// <summary>
        /// Every allowed screen keeps the game's own width, so everything in it fits (the player's choice: wider
        /// windows only gave empty strips, narrower ones cut columns off). Only the height is resized.
        /// </summary>
        public static bool HeightOnly(string screenTypeName) => IsAllowed(screenTypeName);
    }
}
