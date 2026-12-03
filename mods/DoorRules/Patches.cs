using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

/// <summary>
/// Adds DoorRules to every door building config (names ending in "DoorConfig"),
/// found by reflection so DLC doors are included without hard references.
/// </summary>
[HarmonyPatch]
public static class DoorConfigPatch
{
    public static IEnumerable<MethodBase> TargetMethods()
    {
        var found = new List<MethodBase>();
        try
        {
            foreach (var t in SafeTypes(typeof(Db).Assembly))
            {
                try
                {
                    if (!t.Name.EndsWith("DoorConfig", StringComparison.Ordinal)) continue;
                    var m = t.GetMethod("DoPostConfigureComplete",
                        BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly,
                        null, new[] { typeof(GameObject) }, null);
                    if (m != null) found.Add(m);
                }
                catch (Exception e) { Safe.Log("TargetMethods(" + t.Name + ")", e); }
            }
        }
        catch (Exception e) { Safe.Log("TargetMethods", e); }

        if (found.Count == 0)
            Safe.Log("TargetMethods", new Exception("No door configs found; the mod will do nothing."));
        return found;
    }

    private static IEnumerable<Type> SafeTypes(Assembly asm)
    {
        try { return asm.GetTypes(); }
        catch (ReflectionTypeLoadException e)
        {
            var ok = new List<Type>();
            foreach (var t in e.Types) if (t != null) ok.Add(t);
            return ok;
        }
    }

    public static void Postfix(GameObject go)
    {
        try { go.AddOrGet<DoorRules>(); }
        catch (Exception e) { Safe.Log("DoorConfigPatch.Postfix", e); }
    }
}

/// <summary>
/// Creates the separate Door Rules window next to the game's details panel, once per details panel (per game load).
/// The game's own panels are not changed.
/// </summary>
[HarmonyPatch(typeof(DetailsScreen), "OnPrefabInit")]
public static class DetailsScreenPatch
{
    public static void Postfix(DetailsScreen __instance)
    {
        try
        {
            DoorRulesConfig.Load(); // per game load: Options are changed in the main menu between loads
            if (__instance != null) DoorRulesWindow.Create(__instance);
        }
        catch (Exception e) { Safe.Log("DetailsScreenPatch.Postfix", e); }
    }
}

/// <summary>Creates the rule manager once the game world is running.</summary>
[HarmonyPatch(typeof(Game), "OnSpawn")]
public static class GameSpawnPatch
{
    public static void Postfix()
    {
        try
        {
            if (UnityEngine.Object.FindObjectOfType<DoorRulesManager>() != null) return;
            var go = new GameObject("DoorRulesHost");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<DoorRulesManager>();
        }
        catch (Exception e) { Safe.Log("GameSpawnPatch.Postfix", e); }
    }
}
