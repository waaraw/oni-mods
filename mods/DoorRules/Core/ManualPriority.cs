using System.Collections.Generic;

namespace DoorRulesCore
{
    /// <summary>
    /// "Manual Access Control settings win": a Duplicant whose door permission was set by the player in the game's
    /// own Access Control is left alone. The mod tells its own writes apart by remembering what it wrote
    /// (DoorRules.ModWritten, codec below).
    /// </summary>
    public static class ManualPriority
    {
        /// <summary>True if the mod may set this Duplicant's permission.</summary>
        /// <param name="manualWins">The checkbox.</param>
        /// <param name="isDefault">The game has no individual setting for this Duplicant on this door.</param>
        /// <param name="written">What the mod last wrote for this Duplicant, or <see cref="WrittenCodec.None"/>.</param>
        /// <param name="current">The Duplicant's current permission on this door.</param>
        public static bool ModMayWrite(bool manualWins, bool isDefault, int written, int current) =>
            !manualWins || isDefault || (written != WrittenCodec.None && written == current);

        /// <summary>
        /// When a door has no rules any more: true if this Duplicant's permission should go back to Default Access.
        /// Only a permission the mod wrote and that is still unchanged; anything the player set stays.
        /// </summary>
        public static bool ModMayRelease(bool isDefault, int written, int current) =>
            !isDefault && written != WrittenCodec.None && written == current;

        /// <summary>
        /// What to do with one Duplicant on a door with rules. A Duplicant set individually by the player is never
        /// touched. Passing the rules gives access both ways. Failing: by default the Duplicant keeps the door's
        /// default access (the rules only add access to it); with <paramref name="overrideDefault"/> they are blocked.
        /// </summary>
        public static AccessAction Plan(bool passes, bool overrideDefault, bool isDefault, int written, int current)
        {
            if (!ModMayWrite(true, isDefault, written, current)) return AccessAction.Keep; // the player's setting
            if (passes) return AccessAction.Allow;
            if (overrideDefault) return AccessAction.Block;
            return isDefault ? AccessAction.Keep : AccessAction.Release; // back to the door's default
        }
    }

    /// <summary>Result of <see cref="ManualPriority.Plan"/>.</summary>
    public enum AccessAction
    {
        /// <summary>Change nothing; the mod no longer claims this Duplicant.</summary>
        Keep,
        /// <summary>Set Permission.Both and remember it.</summary>
        Allow,
        /// <summary>Set Permission.Neither and remember it.</summary>
        Block,
        /// <summary>Clear the mod's entry: the Duplicant follows the door's default again.</summary>
        Release
    }

    /// <summary>
    /// Save format of DoorRules.ModWritten: "id:permission+1;..." (+1 because the codec drops 0 entries and
    /// Permission.Both is 0). Same separators and tolerance as OverrideCodec.
    /// </summary>
    public static class WrittenCodec
    {
        public const int None = -1;

        public static int Get(IDictionary<int, int> map, int key) =>
            map != null && map.TryGetValue(key, out var v) && v > 0 ? v - 1 : None;

        public static Dictionary<int, int> Parse(string data) => OverrideCodec.Parse(data);

        /// <summary>Records a write; <see cref="None"/> forgets the Duplicant.</summary>
        public static string With(string data, int key, int permission) =>
            OverrideCodec.With(data, key, permission < 0 ? 0 : permission + 1);
    }
}
