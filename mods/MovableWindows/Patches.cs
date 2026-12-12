using System;
using HarmonyLib;

// Every game screen tells the mover when it appears, so a remembered layout is put back at once instead of on the
// mover's next round. Subclasses that skip base.OnSpawn/Show are still found by that round (WindowMover.Update).

[HarmonyPatch(typeof(KScreen), "OnSpawn")]
public static class KScreen_OnSpawn_Patch
{
    public static void Postfix(KScreen __instance)
    {
        try { WindowMover.ScreenAppeared(__instance); }
        catch (Exception e) { Safe.Log("KScreen.OnSpawn postfix", e); }
    }
}

[HarmonyPatch(typeof(KScreen), nameof(KScreen.Activate))]
public static class KScreen_Activate_Patch
{
    public static void Postfix(KScreen __instance)
    {
        try { WindowMover.ScreenAppeared(__instance); }
        catch (Exception e) { Safe.Log("KScreen.Activate postfix", e); }
    }
}

[HarmonyPatch(typeof(KScreen), nameof(KScreen.Show))]
public static class KScreen_Show_Patch
{
    public static void Postfix(KScreen __instance, bool show)
    {
        try { if (show) WindowMover.ScreenAppeared(__instance); }
        catch (Exception e) { Safe.Log("KScreen.Show postfix", e); }
    }
}

// Consumables: the game keeps each row's food/medicine/battery scroller at most 768 wide (TableRow.RefreshScrollers,
// every frame). While that screen updates, its rows get scrollers wide enough for every column that fits on screen;
// the window's own layout then widens to cover them. Every other table screen runs the game's code unchanged.

[HarmonyPatch(typeof(TableScreen), nameof(TableScreen.ScreenUpdate))]
public static class TableScreen_ScreenUpdate_Patch
{
    public static void Prefix(TableScreen __instance) => WideConsumables.Begin(__instance);
    public static void Finalizer() => WideConsumables.End();
}

[HarmonyPatch(typeof(TableRow), nameof(TableRow.RefreshScrollers))]
public static class TableRow_RefreshScrollers_Patch
{
    public static bool Prefix(TableRow __instance) => !WideConsumables.Refresh(__instance);
}
