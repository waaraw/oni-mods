using System;
using System.Runtime.CompilerServices;
using PeterHan.PLib.UI;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The scroll view put around a window the player made smaller than its contents. The window keeps its natural
/// size inside a viewport (RectMask2D + ScrollRect) that takes the window's place and position in its parent, with
/// the game's own scrollbar sprites (as PLib's PScrollPane uses them). The window's children, references and
/// layout are untouched; only the window object moves one level down. Removed again (window put back exactly
/// where it was) as soon as the window is no smaller than its contents.
/// </summary>
public static class ScrollWrap
{
    /// <summary>Name of the inserted viewport object. Paths and window picking skip it.</summary>
    public const string ViewportName = "MovableWindowsViewport";
    private const float TrackSize = 14f;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Build(WrapLink link, RectTransform viewport, RectTransform content)
    {
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.viewport = viewport;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = false;
        scroll.scrollSensitivity = 30f;
        link.Scroll = scroll;
        link.BarH = Bar(viewport, true);
        link.BarV = Bar(viewport, false);
        scroll.horizontalScrollbar = link.BarH.GetComponent<Scrollbar>();
        scroll.verticalScrollbar = link.BarV.GetComponent<Scrollbar>();
        scroll.horizontalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide; // only when needed
        scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
    }

    private static GameObject Bar(RectTransform parent, bool horizontal)
    {
        var go = new GameObject(horizontal ? "Scrollbar H" : "Scrollbar V", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.SetAsLastSibling(); // above the window
        if (horizontal)
        {
            rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 0f); rt.pivot = new Vector2(0.5f, 0f);
            rt.offsetMin = new Vector2(0f, 0f); rt.offsetMax = new Vector2(-TrackSize, TrackSize); // corner left free
        }
        else
        {
            rt.anchorMin = new Vector2(1f, 0f); rt.anchorMax = new Vector2(1f, 1f); rt.pivot = new Vector2(1f, 0.5f);
            rt.offsetMin = new Vector2(-TrackSize, TrackSize); rt.offsetMax = new Vector2(0f, 0f);
        }
        var track = go.AddComponent<Image>();
        track.sprite = horizontal ? PUITuning.Images.ScrollBorderHorizontal : PUITuning.Images.ScrollBorderVertical;
        track.type = Image.Type.Sliced;
        var bar = go.AddComponent<Scrollbar>();
        bar.interactable = true;
        bar.transition = Selectable.Transition.ColorTint;
        bar.colors = PUITuning.Colors.ScrollbarColors;
        bar.SetDirection(horizontal ? Scrollbar.Direction.LeftToRight : Scrollbar.Direction.BottomToTop, true);
        var handle = new GameObject("Handle", typeof(RectTransform));
        var hrt = (RectTransform)handle.transform;
        hrt.SetParent(rt, false);
        hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one;
        hrt.offsetMin = new Vector2(1f, 1f); hrt.offsetMax = new Vector2(-1f, -1f);
        var himg = handle.AddComponent<Image>();
        himg.sprite = horizontal ? PUITuning.Images.ScrollHandleHorizontal : PUITuning.Images.ScrollHandleVertical;
        himg.type = Image.Type.Sliced;
        bar.handleRect = hrt;
        bar.targetGraphic = himg;
        go.SetActive(false); // the ScrollRect shows it when the contents do not fit
        return go;
    }
}

/// <summary>
/// Sits on a wrapped window and keeps its viewport in step with it: hidden window = no scrollbars, destroyed
/// window = viewport destroyed, window moved elsewhere by the game = viewport given up.
/// </summary>
public sealed class WrapLink : MonoBehaviour
{
    internal RectTransform Viewport;
    internal ScrollRect Scroll;
    internal GameObject BarH, BarV;
    internal Vector2 OrigAnchorMin, OrigAnchorMax, OrigPivot;
    /// <summary>Set while the mod itself re-parents the window, so the callbacks below stay out of it.</summary>
    internal bool Detaching;

    private void OnEnable()
    {
        try { SetLive(true); }
        catch (Exception e) { Safe.Log("WrapLink.OnEnable", e); }
    }

    private void OnDisable()
    {
        try { SetLive(false); }
        catch (Exception e) { Safe.Log("WrapLink.OnDisable", e); }
    }

    private void OnDestroy()
    {
        try { if (!Detaching && Viewport != null) Destroy(Viewport.gameObject); }
        catch (Exception e) { Safe.Log("WrapLink.OnDestroy", e); }
    }

    private void OnTransformParentChanged()
    {
        try { if (!Detaching && transform.parent != Viewport) WindowMover.WrapBroken(this); }
        catch (Exception e) { Safe.Log("WrapLink.OnTransformParentChanged", e); }
    }

    internal void SetLive(bool on)
    {
        if (Scroll != null) Scroll.enabled = on;
        if (!on)
        {
            if (BarH != null) BarH.SetActive(false);
            if (BarV != null) BarV.SetActive(false);
        }
    }
}
