using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using MovableWindowsCore;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Consumables shows all its food, medicine and battery columns: the rows' horizontal scrollers get as wide as their
/// columns (TableFill.ScrollerWidth), limited to what fits on screen. Only while ConsumablesTableScreen.ScreenUpdate
/// runs (Begin/End); any failure gives the row back to the game's own code.
/// </summary>
public static class WideConsumables
{
    private const float ScreenMargin = 80f; // window units kept free beside the window
    private static float room = float.NaN;  // widest scroller that fits, while Consumables updates; NaN = not active
    private static float lastWidth = TableFill.GameScrollerCap;
    private static RectTransform canvas;
    private static readonly Vector3[] corners = new Vector3[4];
    private static AccessTools.FieldRef<TableRow, Dictionary<string, GameObject>> scrollers, borders;
    private static bool broken;

    public static void Begin(TableScreen screen)
    {
        room = float.NaN;
        if (broken) return;
        try
        {
            if (!(screen is ConsumablesTableScreen)) return;
            var rt = screen.transform as RectTransform;
            if (rt == null) return;
            if (canvas == null)
            {
                var c = rt.GetComponentInParent<Canvas>();
                if (c == null || c.rootCanvas == null) return;
                canvas = c.rootCanvas.transform as RectTransform;
                if (canvas == null) return;
            }
            float ppu = rt.lossyScale.x;
            if (ppu < 0.0001f) return;
            canvas.GetWorldCorners(corners);
            float screenWidth = (corners[2].x - corners[0].x) / ppu;
            float rest = rt.rect.width - lastWidth; // the window without its scroller, as laid out last frame
            room = screenWidth - ScreenMargin - rest;
        }
        catch (Exception e) { broken = true; room = float.NaN; Safe.Log("WideConsumables.Begin", e); }
    }

    public static void End() => room = float.NaN;

    /// <summary>True when the row was handled here (the game's own RefreshScrollers is then skipped).</summary>
    public static bool Refresh(TableRow row)
    {
        if (float.IsNaN(room) || broken) return false;
        try { return Widen(row); }
        catch (Exception e) { broken = true; Safe.Log("WideConsumables.Refresh", e); return false; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Widen(TableRow row)
    {
        if (scrollers == null)
        {
            scrollers = AccessTools.FieldRefAccess<TableRow, Dictionary<string, GameObject>>("scrollers");
            borders = AccessTools.FieldRefAccess<TableRow, Dictionary<string, GameObject>>("scrollerBorders");
        }
        var s = scrollers(row);
        var b = borders(row);
        if (s == null || b == null) return false;
        // the game's own steps (TableRow.RefreshScrollers), with the wider limit
        foreach (var kv in s)
        {
            var sr = kv.Value.transform.parent.GetComponent<ScrollRect>();
            var le = sr.GetComponent<LayoutElement>();
            float content = sr.content.sizeDelta.x;
            float w = TableFill.ScrollerWidth(content, room);
            if (le.minWidth != w) le.minWidth = w;
            // every column shown: the row's scroller is switched off, so the mouse wheel and drags reach the list
            // (an enabled scroller takes the wheel even when it has nothing to scroll)
            bool scrolls = TableFill.ScrollsSideways(content, w);
            if (sr.enabled != scrolls)
            {
                if (!scrolls) sr.horizontalNormalizedPosition = 0f;
                sr.enabled = scrolls;
            }
            lastWidth = w;
        }
        foreach (var kv in b)
        {
            var rt = kv.Value.transform as RectTransform;
            var sr = s[kv.Key].transform.parent.GetComponent<ScrollRect>();
            float w = sr.GetComponent<LayoutElement>().minWidth;
            if (rt.sizeDelta.x != w) rt.sizeDelta = new Vector2(w, rt.sizeDelta.y);
            bool framed = TableFill.ScrollsSideways(sr.content.sizeDelta.x, w); // the black frame only around a scroller
            if (kv.Value.activeSelf != framed) kv.Value.SetActive(framed);
        }
        return true;
    }
}
