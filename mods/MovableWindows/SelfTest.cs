using System;
using System.Collections;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using MovableWindowsCore;
using UnityEngine;

/// <summary>
/// Developer self-test, off for every player: it runs only if the file selftest.txt exists in the mod's config
/// folder (its first line names a folder for screenshots). It never loads or saves a game: once a colony has been
/// loaded the normal way (loading over a game that is starting crashes it), it opens Vitals,
/// Consumables, Priorities and Schedule one by one, moves, resizes and scales each through the same code a mouse
/// drag uses, and after every step logs measured sizes and takes an in-game screenshot. Layouts are kept in
/// memory only: the player's layout file is never read or written while it runs.
/// </summary>
public sealed class SelfTest : MonoBehaviour
{
    public const string FlagFile = "selftest.txt";
    private static readonly string[] Names = { "Vitals", "Consumables", "Priorities", "Schedule" };
    private string shots;

    /// <summary>Called once when the window mover starts. Does nothing unless the flag file exists.</summary>
    public static void TryStart(GameObject host)
    {
        try
        {
            string flag = Path.Combine(MovableWindowsConfig.ConfigFolder(), FlagFile);
            if (!File.Exists(flag)) return;
            string dir = File.ReadAllText(flag).Trim();
            if (dir.Length == 0 || !Directory.Exists(dir)) { Safe.Info("self-test: flag found but its folder does not exist; not run"); return; }
            WindowLayouts.UseMemoryOnly();
            var t = host.AddComponent<SelfTest>();
            t.shots = dir;
            Safe.Info("self-test: on (layouts in memory only)");
        }
        catch (Exception e) { Safe.Log("SelfTest.TryStart", e); }
    }

    private void Start() => StartCoroutine(Run());

    private static IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

    private IEnumerator Run()
    {
        float giveUp = Time.realtimeSinceStartup + 300f;
        while (!Do("game ready", GameReady))
        {
            if (Time.realtimeSinceStartup > giveUp) { Safe.Info("self-test: no colony loaded within 5 minutes; not run"); yield break; }
            yield return Wait(1f);
        }
        Safe.Info("self-test: colony loaded, starting in 15 s");
        yield return Wait(15f);
        for (int i = 0; i < Names.Length; i++)
        {
            string n = Names[i];
            KScreen s = null;
            if (!Do(n + " find", () => (s = ScreenFor(i)) != null)) continue;
            Do(n + " open", () => Show(s, true)); yield return Wait(2.5f);
            yield return StartCoroutine(Shot(n + "-1-first-open")); Measure(s, n, "first open"); yield return Wait(0.5f);
            Do(n + " close", () => Show(s, false)); yield return Wait(1f);
            Do(n + " reopen", () => Show(s, true)); yield return Wait(2.5f);
            yield return StartCoroutine(Shot(n + "-2-reopen")); Measure(s, n, "reopen");
            Do(n + " top bar", () => { Safe.Info("self-test: " + n + " top bar: " + WindowMover.Instance.TestTopBar(Rt(s))); return true; });
            Do(n + " move", () => WindowMover.Instance.TestGesture(Gesture.Move, Rt(s), new Vector2(-150f, -60f)));
            yield return Wait(1.5f); yield return StartCoroutine(Shot(n + "-3-moved")); Measure(s, n, "moved");
            Do(n + " bigger", () => WindowMover.Instance.TestGesture(Gesture.Stretch, Rt(s), new Vector2(300f, -250f)));
            yield return Wait(2f); yield return StartCoroutine(Shot(n + "-4-bigger")); Measure(s, n, "bigger");
            Do(n + " close", () => Show(s, false)); yield return Wait(1f);
            Do(n + " reopen", () => Show(s, true)); yield return Wait(2.5f);
            yield return StartCoroutine(Shot(n + "-5-bigger-reopened")); Measure(s, n, "bigger, reopened");
            Do(n + " smaller", () => WindowMover.Instance.TestGesture(Gesture.Stretch, Rt(s), new Vector2(-600f, 500f)));
            yield return Wait(2f); yield return StartCoroutine(Shot(n + "-6-smaller")); Measure(s, n, "smaller");
            Do(n + " scale", () => WindowMover.Instance.TestGesture(Gesture.Scale, Rt(s), new Vector2(120f, 0f)));
            yield return Wait(2f); yield return StartCoroutine(Shot(n + "-7-scaled")); Measure(s, n, "scaled");
            Do(n + " reset", () => { WindowLayouts.ResetAll(); return true; });
            yield return Wait(2f); yield return StartCoroutine(Shot(n + "-8-reset")); Measure(s, n, "reset");
            Do(n + " close", () => Show(s, false)); yield return Wait(1f);
        }
        Safe.Info("self-test: done");
    }

    private static bool Do(string what, Func<bool> step)
    {
        try { return step(); }
        catch (Exception e) { Safe.Log("self-test " + what, e); return false; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool GameReady() => Game.Instance != null && ManagementMenu.Instance != null && WindowMover.Instance != null;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static KScreen ScreenFor(int i)
    {
        var m = ManagementMenu.Instance;
        switch (i)
        {
            case 0: return m.vitalsScreen;
            case 1: return m.consumablesScreen;
            case 2: return m.jobsScreen;
            case 3: return m.scheduleScreen;
            default: return null;
        }
    }

    /// <summary>Opens or closes a screen the way the game's toolbar does (ManagementMenu.ToggleScreen).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Show(KScreen s, bool show)
    {
        if (show && !s.IsActive()) s.Activate();
        s.Show(show);
        return true;
    }

    private static RectTransform Rt(KScreen s) => s.transform as RectTransform;

    /// <summary>Captures exactly this frame (CaptureScreenshot writes later, so its pictures can show a later step).</summary>
    private IEnumerator Shot(string name)
    {
        yield return new WaitForEndOfFrame();
        try
        {
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            byte[] png = tex.EncodeToPNG();
            Destroy(tex);
            File.WriteAllBytes(Path.Combine(shots, name + ".png"), png);
        }
        catch (Exception e) { Safe.Log("self-test screenshot", e); }
    }

    /// <summary>Window rect, record, and every active direct child: size and gap between its bottom/right and the window's.</summary>
    private static void Measure(KScreen s, string name, string step)
    {
        try
        {
            var rt = Rt(s);
            var sb = new StringBuilder();
            sb.Append("self-test: ").Append(name).Append(" [").Append(step).Append("] window ")
              .Append(Size(rt.rect.size)).Append(" scale ").Append(rt.localScale.x.ToString("0.##"))
              .Append(" pos ").Append(Size(rt.anchoredPosition)).Append(" | ").Append(WindowMover.Instance.TestRecord(rt));
            var wc = new Vector3[4]; rt.GetWorldCorners(wc);
            Vector2 wMin = rt.InverseTransformPoint(wc[0]), wMax = rt.InverseTransformPoint(wc[2]);
            var cc = new Vector3[4];
            for (int i = 0; i < rt.childCount; i++)
            {
                var c = rt.GetChild(i) as RectTransform;
                if (c == null || !c.gameObject.activeSelf) continue;
                c.GetWorldCorners(cc);
                Vector2 cMin = rt.InverseTransformPoint(cc[0]), cMax = rt.InverseTransformPoint(cc[2]);
                sb.Append("\n    ").Append(c.name).Append(' ').Append(Size(c.rect.size))
                  .Append(" right gap ").Append((wMax.x - cMax.x).ToString("0")).Append(" bottom gap ").Append((cMin.y - wMin.y).ToString("0"));
            }
            Safe.Info(sb.ToString());
        }
        catch (Exception e) { Safe.Log("self-test measure", e); }
    }

    private static string Size(Vector2 v) => v.x.ToString("0") + "x" + v.y.ToString("0");
}
