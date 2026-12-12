using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

/// <summary>
/// Mod entry point. Every step is isolated: a failure (e.g. a game update renamed a patched method) is logged and
/// only switches off that part; the game always keeps loading.
/// </summary>
public class ModEntry : KMod.UserMod2
{
    public override void OnLoad(Harmony harmony)
    {
        // No base.OnLoad: PatchAll stops at the first broken patch. Each patch class is applied on its own instead.
        Step("PLib", () => PeterHan.PLib.Core.PUtil.InitLibrary(false)); // PLib is merged into this DLL
        Step("Options", RegisterOptions);
        Step("Config", MovableWindowsConfig.Load);
        int ok = 0, failed = 0;
        foreach (var type in PatchTypes())
        {
            try { harmony.CreateClassProcessor(type).Patch(); ok++; }
            catch (Exception e) { failed++; Safe.Log("Patch " + type.Name, e); }
        }
        Safe.Info("loaded (" + ok + " patches" + (failed > 0 ? ", " + failed + " FAILED: see warnings above" : "") + ")");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RegisterOptions() => new PeterHan.PLib.Options.POptions().RegisterOptions(this, typeof(MovableWindowsOptions));

    /// <summary>Classes in this assembly marked [HarmonyPatch]. Merged PLib classes are not ours and are skipped.</summary>
    private static System.Collections.Generic.List<Type> PatchTypes()
    {
        var list = new System.Collections.Generic.List<Type>();
        Type[] types;
        try { types = typeof(ModEntry).Assembly.GetTypes(); }
        catch (ReflectionTypeLoadException e) { types = e.Types; Safe.Log("GetTypes", e); }
        foreach (var t in types)
        {
            try
            {
                if (t == null || t.Namespace != null) continue; // our patches live in the global namespace
                if (t.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0) list.Add(t);
            }
            catch (Exception e) { Safe.Log("PatchTypes", e); }
        }
        return list;
    }

    private static void Step(string what, System.Action action) // the game has a global type named Action
    {
        try { action(); }
        catch (Exception e) { Safe.Log("OnLoad " + what, e); }
    }
}
