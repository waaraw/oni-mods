using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Diagnostics: writes the layout structure of each allowed screen to Player.log once per game start (window layouts
/// live in the game's prefabs, not in its code, so this is how they are learned). Also names every non-game screen
/// type once, so screens added by other mods can be identified. Local log only; nothing leaves the PC.
/// </summary>
public static class LayoutDump
{
    private const int MaxDepth = 4, MaxLines = 120, SameNameShown = 2;
    private static readonly HashSet<string> dumped = new HashSet<string>(StringComparer.Ordinal);
    private static readonly HashSet<string> named = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Logs the type of a screen that does not come from the game, once per type.</summary>
    public static void NameForeignScreen(KScreen s)
    {
        try
        {
            var t = s.GetType();
            var asm = t.Assembly.GetName().Name;
            if (asm == "Assembly-CSharp" || asm == "Assembly-CSharp-firstpass" || !named.Add(t.FullName)) return;
            Safe.Info("screen type from a mod: " + t.FullName + " (" + asm + ")");
        }
        catch (Exception e) { Safe.Log("LayoutDump.NameForeignScreen", e); }
    }

    /// <summary>Logs the screen's parents and children down to <see cref="MaxDepth"/>, once per screen type.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Dump(KScreen s)
    {
        try
        {
            if (s == null || !dumped.Add(s.GetType().Name)) return;
            var sb = new StringBuilder();
            sb.Append("layout of ").Append(s.GetType().Name).Append(" (parents, outermost last):\n");
            for (var t = s.transform.parent; t != null; t = t.parent)
            {
                sb.Append("  ^ ");
                Node(sb, t);
                if (t.GetComponent<Canvas>() != null && t.parent == null) break;
            }
            sb.Append("  children:\n");
            int lines = 0;
            Walk(sb, s.transform, 0, ref lines);
            if (lines >= MaxLines) sb.Append("  ... (cut at ").Append(MaxLines).Append(" lines)\n");
            Safe.Info(sb.ToString());
        }
        catch (Exception e) { Safe.Log("LayoutDump.Dump", e); }
    }

    private static void Walk(StringBuilder sb, Transform t, int depth, ref int lines)
    {
        if (lines >= MaxLines) return;
        sb.Append(' ', 2 + depth * 2);
        Node(sb, t);
        lines++;
        if (depth >= MaxDepth) return;
        string last = null;
        int same = 0;
        for (int i = 0; i < t.childCount; i++)
        {
            var c = t.GetChild(i);
            if (c.name == last) { if (++same >= SameNameShown) continue; }
            else { last = c.name; same = 0; }
            Walk(sb, c, depth + 1, ref lines);
        }
    }

    private static void Node(StringBuilder sb, Transform t)
    {
        sb.Append(t.name);
        if (!t.gameObject.activeSelf) sb.Append(" [off]");
        if (t is RectTransform rt)
        {
            sb.Append(" a").Append(V(rt.anchorMin)).Append('-').Append(V(rt.anchorMax))
              .Append(" p").Append(V(rt.pivot)).Append(" pos").Append(V(rt.anchoredPosition))
              .Append(" sd").Append(V(rt.sizeDelta)).Append(" rect").Append(V(rt.rect.size));
            var sc = rt.localScale;
            if (sc.x != 1f || sc.y != 1f) sb.Append(" scale").Append(F(sc.x));
        }
        var le = t.GetComponent<LayoutElement>();
        if (le != null)
            sb.Append(" LE(").Append(le.ignoreLayout ? "ignore " : "").Append("min ").Append(F(le.minWidth)).Append('/').Append(F(le.minHeight))
              .Append(" pref ").Append(F(le.preferredWidth)).Append('/').Append(F(le.preferredHeight))
              .Append(" flex ").Append(F(le.flexibleWidth)).Append('/').Append(F(le.flexibleHeight)).Append(')');
        var hv = t.GetComponent<HorizontalOrVerticalLayoutGroup>();
        if (hv != null)
            sb.Append(hv is HorizontalLayoutGroup ? " HLG(" : " VLG(").Append("ctrl ").Append(B(hv.childControlWidth)).Append(B(hv.childControlHeight))
              .Append(" expand ").Append(B(hv.childForceExpandWidth)).Append(B(hv.childForceExpandHeight)).Append(hv.enabled ? "" : " off").Append(')');
        if (t.GetComponent<GridLayoutGroup>() != null) sb.Append(" Grid");
        var f = t.GetComponent<ContentSizeFitter>();
        if (f != null) sb.Append(" CSF(").Append(f.horizontalFit).Append('/').Append(f.verticalFit).Append(f.enabled ? "" : " off").Append(')');
        var sr = t.GetComponent<ScrollRect>();
        if (sr != null) sb.Append(" Scroll(").Append(sr.horizontal ? "h" : "").Append(sr.vertical ? "v" : "").Append(')');
        if (t.GetComponent<RectMask2D>() != null || t.GetComponent<Mask>() != null) sb.Append(" Mask");
        if (t.GetComponent<Canvas>() != null) sb.Append(" Canvas");
        var ks = t.GetComponent<KScreen>();
        if (ks != null) sb.Append(" KScreen:").Append(ks.GetType().Name);
        sb.Append('\n');
    }

    private static string F(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);
    private static string B(bool b) => b ? "1" : "0";
    private static string V(Vector2 v) => "(" + F(v.x) + "," + F(v.y) + ")";
}
