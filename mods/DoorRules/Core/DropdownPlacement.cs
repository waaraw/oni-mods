namespace DoorRulesCore
{
    /// <summary>
    /// Which way a dropdown list opens. Down (the PLib default) when it fits below the box; otherwise toward the
    /// side with more room (so up whenever it fits above). Unknown sizes (NaN) keep the default.
    /// </summary>
    public static class DropdownPlacement
    {
        public static bool OpensUpward(float spaceBelow, float spaceAbove, float listHeight)
        {
            if (float.IsNaN(listHeight)) return false;
            if (listHeight <= spaceBelow) return false; // NaN room compares false: down
            return spaceAbove > spaceBelow;
        }
    }
}
