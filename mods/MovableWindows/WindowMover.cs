using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MovableWindowsCore;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// The one manager of the mod (no per-window Update loops). Only the screens in ScreenFilter (Vitals, Consumables,
/// Priorities, Schedule) are touched; every other UI element keeps the game's behaviour.
/// - Move: a left drag that starts in a window's top bar (top 32 px x UI scale), not on a button or other control
///   there, moves the window. No key needed; a plain click never moves it (5 px threshold).
/// - Resize: the resize icon in the bottom-right corner of the window under the mouse (drawn on the mod's own top
///   canvas, so the game's windows are not edited) sets width and height. Smaller than the contents = the contents
///   keep their size and the window gets scrollbars (ScrollWrap).
/// - Scale: while Alt is held, an invisible full-screen blocker on top of all UI takes the mouse (neither the
///   game's UI nor world tools see the click); Alt + right-drag scales the window under the mouse.
/// - Remembered layouts are put back whenever a window appears (KScreen patches) and checked round-robin, a few
///   per frame, so a window the game re-creates or re-positions gets the player's layout again.
/// </summary>
public sealed class WindowMover : MonoBehaviour
{
    public static WindowMover Instance { get; private set; }

    private const int SortingOrder = 32000;   // above every game canvas
    private const int KeysPerFrame = 4;
    private const int MaxErrors = 20;
    private const float EdgeWidth = 2f;
    private static readonly Color Accent = new Color32(0xA5, 0x49, 0x7B, 0xFF);   // the game's pink accent

    private sealed class Tracked
    {
        public RectTransform Rt;
        public readonly TrackState State = new TrackState();
        public WrapLink Wrap;
        public V2 Natural;
        /// <summary>The window has scroll views of its own: never add the mod's scrollbars.</summary>
        public bool OwnScroll;
        /// <summary>The window was taken out of its parent's layout group so position and size stick.</summary>
        public LayoutElement Freed;
        public bool FreedAdded, FreedWasIgnoring;
        /// <summary>The window's own ContentSizeFitter (never paused) and its layout group.</summary>
        public ContentSizeFitter Fitter;
        public LayoutGroup Group;
        /// <summary>LayoutElement through which a bigger size on a fitted axis is passed to the game's layout.</summary>
        public LayoutElement Override;
        public bool OverrideAdded;
        public float OrigMinW, OrigPrefW, OrigMinH, OrigPrefH;
        /// <summary>What the mod last wrote there: a different value now was set by the game and becomes the base.</summary>
        public float WrittenMinW = float.NaN, WrittenPrefW = float.NaN, WrittenMinH = float.NaN, WrittenPrefH = float.NaN;
        /// <summary>The screen's type name, the extra height now shown, and the root canvas (for the screen's edge).</summary>
        public string Screen;
        public float ShownDh, ShownDx, ShownDy;
        public RectTransform CanvasRt;
        /// <summary>Table screens (Vitals, Consumables, Priorities): their row list and rows get the extra space.</summary>
        public TableScreen Table;
        public LayoutElement List;
        public float ListGameFlexible = -1f;
        /// <summary>Resized in height only (ScreenFilter.HeightOnly).</summary>
        public bool HeightOnly;
    }

    private readonly Dictionary<string, Tracked> tracked = new Dictionary<string, Tracked>(StringComparer.Ordinal);
    private readonly List<string> keys = new List<string>();
    private int keysVersion = -1, keysExtra, next;
    private readonly List<string> extraKeys = new List<string>(); // windows with a height from Options, no layout
    private static readonly Vector3[] corners = new Vector3[4];

    private GameObject overlay, blocker;
    private Image[] edges;
    private readonly List<KScreen> screens = new List<KScreen>(); // allowed screens seen so far
    private bool outlineShown;

    // reusable buffers: nothing is allocated per frame
    private readonly List<RaycastResult> hits = new List<RaycastResult>();
    private readonly List<NodeInfo> chain = new List<NodeInfo>();
    private readonly List<RectTransform> chainRts = new List<RectTransform>();
    private readonly List<string> names = new List<string>();
    private readonly List<MonoBehaviour> comps = new List<MonoBehaviour>();
    private readonly Vector3[] worldCorners = new Vector3[4];
    private PointerEventData probe;
    private UnityEngine.EventSystems.EventSystem probeSystem; // the game has its own global EventSystem class
    private Vector2 lastHoverPos = new Vector2(float.NaN, float.NaN);
    private RectTransform hoverTarget;

    // a left press on a top bar, waiting to pass the move threshold
    private bool armed;
    private RectTransform armRt;
    private Vector2 armPress;

    // the gesture in progress
    private bool dragging;
    private Gesture gesture;
    private RectTransform dragRt;
    private Camera dragCam;
    private string dragKey;
    private LayoutRecord startRecord;
    private Vector2 startLocal, startScreen;
    private V2 unitsPerPixel; // fixed at the press: the drag never re-reads the parent's position
    private V2 startSize;
    private int framesWithoutButton;

    private int errors;
    private KScreen pendingDump;
    private float dumpAt;

    // ---- creation -------------------------------------------------------------------------------------------

    /// <summary>Called by every KScreen that spawns, activates or shows (Patches.cs).</summary>
    public static void ScreenAppeared(KScreen screen)
    {
        if (screen == null) return;
        if (Instance == null) Create();
        if (Instance != null && Instance.enabled) Instance.OnScreenAppeared(screen);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Create()
    {
        var go = new GameObject("MovableWindows");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<WindowMover>();
        if (Instance.overlay == null) { Destroy(go); Instance = null; return; } // Awake failed and logged why
        SelfTest.TryStart(go); // developer self-test; only with a flag file, never for players
        Safe.Info("window mover ready");
    }

    private void Awake()
    {
        try { BuildOverlay(); }
        catch (Exception e) { Safe.Log("WindowMover.Awake", e); overlay = null; enabled = false; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void BuildOverlay()
    {
        overlay = new GameObject("MovableWindowsOverlay", typeof(RectTransform));
        overlay.transform.SetParent(transform, false);
        var canvas = overlay.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; // 1 canvas unit = 1 screen pixel: icon and outline use pixels
        canvas.sortingOrder = SortingOrder;
        overlay.AddComponent<GraphicRaycaster>();

        blocker = new GameObject("AltBlocker", typeof(RectTransform));
        blocker.transform.SetParent(overlay.transform, false);
        var brt = (RectTransform)blocker.transform;
        brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.zero; brt.pivot = Vector2.zero; // placed over one window (CoverWindow)
        var img = blocker.AddComponent<Image>();
        img.color = new Color(0f, 0f, 0f, 0f); // invisible, but still a raycast target
        img.raycastTarget = true;
        blocker.AddComponent<AltOverlay>();
        blocker.SetActive(false); // on only while Alt is held

        edges = new Image[4];
        for (int i = 0; i < 4; i++) edges[i] = Piece("Edge" + i, Accent, false);
    }

    private Image Piece(string name, Color color, bool raycast)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(overlay.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.zero; rt.pivot = Vector2.zero;
        var img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = raycast;
        go.SetActive(false);
        return img;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---- every frame ----------------------------------------------------------------------------------------

    private void Update()
    {
        try
        {
            if (overlay == null) return;
            bool focused = Application.isFocused;
            bool held = OverlayRules.ModifierHeld(Input.GetKey(KeyCode.LeftAlt), Input.GetKey(KeyCode.RightAlt), Input.GetKey(KeyCode.LeftControl));
            if (dragging) CheckStuckDrag();
            bool scaling = dragging && (gesture == Gesture.Scale || gesture == Gesture.Stretch); // an Alt gesture runs
            bool block = OverlayRules.Active(held, focused, scaling) && (scaling || hoverTarget != null);
            if (blocker.activeSelf != block) blocker.SetActive(block);
            if (block && !scaling) CoverWindow(blocker, Outer(hoverTarget)); // Alt-clicks elsewhere reach the game as usual
            UpdateTopBarMove(held);
            UpdateHover(OverlayRules.Active(held, focused, scaling));
            MaintainSome();
            if (pendingDump != null && Time.unscaledTime >= dumpAt) { LayoutDump.Dump(pendingDump); pendingDump = null; }
        }
        catch (Exception e) { Fail("Update", e); }
    }

    /// <summary>A drag whose end the event system never reported (focus lost mid-drag) ends here.</summary>
    private void CheckStuckDrag()
    {
        if (Input.GetMouseButton(0) || Input.GetMouseButton(1)) { framesWithoutButton = 0; return; }
        if (++framesWithoutButton > 3) EndGesture();
    }

    /// <summary>Top-bar moves, by polling: the press itself still goes to the game, which ignores it there.</summary>
    private void UpdateTopBarMove(bool altHeld)
    {
        if (!dragging && !armed && Input.GetMouseButtonDown(0)) TryArm(altHeld);
        if (!armed) return;
        if (!Input.GetMouseButton(0))
        {
            armed = false;
            if (dragging && gesture == Gesture.Move) EndGesture();
            return;
        }
        Vector2 mp = Input.mousePosition;
        if (!dragging)
        {
            if (armRt == null) { armed = false; return; }
            if (!Interaction.PastThreshold(new V2(armPress.x, armPress.y), new V2(mp.x, mp.y))) return;
            if (!BeginGesture(Gesture.Move, armRt, armPress)) { armed = false; return; }
        }
        if (dragging && gesture == Gesture.Move) DragGesture(mp);
    }

    private void TryArm(bool altHeld)
    {
        Vector2 mp = Input.mousePosition;
        var rt = Pick(mp, out bool own, out Transform hit);
        if (rt == null) return;
        var outer = Outer(rt);
        ScreenRect(outer, CameraFor(outer), out float x0, out float y0, out float x1, out float y1);
        float strip = Interaction.Scaled(Interaction.TopBarHeight, UiScale(outer));
        bool inBar = Interaction.InTopBar(new V2(mp.x, mp.y), x0, y0, x1, y1, strip);
        bool interactive = inBar && !own && IsInteractive(hit, rt);
        if (!Interaction.StartsMove(Interaction.Left, inBar, interactive, own, altHeld)) return;
        armed = true; armRt = rt; armPress = mp;
    }

    private void UpdateHover(bool altOn)
    {
        if (!dragging)
        {
            Vector2 mp = Input.mousePosition;
            if (mp != lastHoverPos || hoverTarget == null || Time.frameCount % 15 == 0)
            {
                lastHoverPos = mp;
                hoverTarget = Pick(mp, out _, out _);
            }
        }
        var target = dragging ? dragRt : hoverTarget;
        bool outline = OverlayRules.ShowOutline(MovableWindowsConfig.ShowOutline, altOn, target != null);
        SetOutline(outline ? Outer(target) : null);
    }

    private void MaintainSome()
    {
        var store = WindowLayouts.Store;
        if (keysVersion != store.Version || keysExtra != extraKeys.Count)
        {
            keys.Clear();
            foreach (var k in store.Keys) keys.Add(k);
            foreach (var k in extraKeys) if (!store.TryGet(k, out _)) keys.Add(k);
            keysVersion = store.Version;
            keysExtra = extraKeys.Count;
        }
        int n = keys.Count < KeysPerFrame ? keys.Count : KeysPerFrame;
        for (int i = 0; i < n; i++)
        {
            if (next >= keys.Count) next = 0;
            var key = keys[next++];
            if (dragging && key == dragKey) continue;
            FindAndApply(key);
        }
    }

    // ---- applying remembered layouts ------------------------------------------------------------------------

    private void OnScreenAppeared(KScreen screen)
    {
        try
        {
            LayoutDump.NameForeignScreen(screen);
            if (screen.GetType().Name == MovableWindowsConfig.Attributes) { SizeAttributes(screen); return; }
            if (!ScreenFilter.IsAllowed(screen.GetType().Name)) return;
            pendingDump = screen; dumpAt = Time.unscaledTime + 1f; // after its first layout pass
            if (!screens.Contains(screen)) screens.Add(screen);
            var store = WindowLayouts.Store;
            string screenKey = KeyOf(screen.transform);
            if (screenKey == null) return;
            string name = screen.GetType().Name;
            if ((MovableWindowsConfig.HeightFor(name) > 0 || MovableWindowsConfig.ScaleFor(name) > 0) && !store.TryGet(screenKey, out _) && !extraKeys.Contains(screenKey))
            {
                extraKeys.Add(screenKey); // a height from Options: kept up like a remembered layout
                FindAndApply(screenKey);
            }
            if (store.Count == 0) return;
            foreach (var key in store.Keys)
                if (PathKey.IsWithin(key, screenKey)) { FindAndApply(key); }
        }
        catch (InvalidOperationException) { } // the list changed during the loop; the round-robin catches up
        catch (Exception e) { Fail("ScreenAppeared", e); }
    }

    private void FindAndApply(string key)
    {
        tracked.TryGetValue(key, out var tr);
        if (tr == null || tr.Rt == null || !tr.Rt.gameObject.activeInHierarchy)
        {
            var go = GameObject.Find(key); // active objects only: a closed window waits until it is shown
            if (go == null) return;
            var rt = go.transform as RectTransform;
            if (rt == null) return;
            var own = rt.GetComponent<KScreen>();
            if (own == null || !ScreenFilter.IsAllowed(own.GetType().Name))
            {
                // a layout for anything but a whole allowed window (an earlier version, or a part of one): forget it
                if (WindowLayouts.Store.Remove(key)) { WindowLayouts.Save(); Safe.Info("dropped the layout of a window outside the allowed screens"); }
                return;
            }
            if (tr == null || tr.Rt != rt) { tr = NewTracked(rt); tracked[key] = tr; }
        }
        Apply(key, tr);
    }

    private Tracked Track(string key, RectTransform rt)
    {
        if (!tracked.TryGetValue(key, out var tr) || tr.Rt != rt) { tr = NewTracked(rt); tracked[key] = tr; }
        return tr;
    }

    private static Tracked NewTracked(RectTransform rt) =>
        new Tracked
        {
            Rt = rt, OwnScroll = rt.GetComponentInChildren<ScrollRect>(true) != null, Table = rt.GetComponent<TableScreen>(),
            Fitter = rt.GetComponent<ContentSizeFitter>(), Group = rt.GetComponent<LayoutGroup>(),
            Screen = ScreenName(rt), HeightOnly = ScreenFilter.HeightOnly(ScreenName(rt)),
        };

    private static string ScreenName(RectTransform rt)
    {
        var ks = rt.GetComponent<KScreen>();
        return ks == null ? null : ks.GetType().Name;
    }


    private static void Apply(string key, Tracked tr)
    {
        if (!WindowLayouts.Store.TryGet(key, out var r)) r = LayoutRecord.Identity;
        ApplyRecord(tr, r);
    }

    /// <summary>Shows a layout: scroll view in or out as needed, then position/size/scale on the outer object.</summary>
    /// <summary>Shows the record on the window; returns the record actually shown (raised to the layout minimum).</summary>
    private static LayoutRecord ApplyRecord(Tracked tr, LayoutRecord r)
    {
        if (ScaleRules.TryWindowScale(MovableWindowsConfig.ScaleFor(tr.Screen), GameUiScale(tr.Rt), out var optionScale))
            r = r.WithScale(optionScale); // a scale set in Options wins over the game's UI scale and Alt + right-drag
        if (HeightRules.TryExtraForPixels(MovableWindowsConfig.HeightFor(tr.Screen), tr.Rt.lossyScale.y, tr.Rt.rect.height, tr.ShownDh, out var optionDh))
            r = r.WithSize(r.Dw, optionDh); // a height set in Options wins over Alt + left-drag
        if (!r.IsIdentity)
        {
            var min = LayoutMin(tr);
            bool wrappedNow = tr.Wrap != null && tr.Wrap.Viewport != null;
            if (!wrappedNow && !Resize.LaidOut(new V2(tr.Rt.rect.width, tr.Rt.rect.height), min))
                return r; // not laid out yet (just opened): measure nothing, change nothing; tried again later
            if (!tr.State.HasBase) WriteTransform(tr.Rt, tr.State, LayoutRecord.Identity); // learn the game's values
            if (tr.OwnScroll && tr.State.HasBase) r = Resize.FloorAtLayoutMin(r, tr.State.BaseSize, min);
            // a fitted axis never gets smaller than the fitter makes it (the contents would spill out)
            if (FitsWidth(tr) && r.Dw < 0f) r = r.WithSize(0f, r.Dh);
            if (tr.HeightOnly && r.Dw != 0f) r = r.WithSize(0f, r.Dh);
            if (FitsHeight(tr) && r.Dh < 0f && !tr.OwnScroll) r = r.WithSize(r.Dw, 0f); // its own scroll view: may shrink
            r = KeepOnScreen(tr, r); // inside the screen; a taller window stops at its bottom
        }
        SizeOverride(tr, r);
        if (r.IsIdentity) Unfree(tr); else Free(tr);
        if (tr.Table != null) FillTable(tr, r);
        bool wrapped = tr.Wrap != null && tr.Wrap.Viewport != null;
        bool need = Resize.NeedsScrolling(r) && !tr.OwnScroll; // a window that scrolls itself just gets smaller
        if (need && !wrapped) wrapped = Wrap(tr, r);
        else if (!need && wrapped) { Unwrap(tr); wrapped = false; }
        if (need && !wrapped) r = r.WithSize(Math.Max(0f, r.Dw), Math.Max(0f, r.Dh)); // no scroll view: never squeeze
        if (!need && wrapped) { Unwrap(tr); wrapped = false; }
        tr.ShownDh = r.IsIdentity ? 0f : r.Dh;
        tr.ShownDx = r.IsIdentity ? 0f : r.Dx;
        tr.ShownDy = r.IsIdentity ? 0f : r.Dy;
        if (!wrapped) { WriteTransform(tr.Rt, tr.State, r, FitsWidth(tr), FitsHeight(tr)); return r; }
        WriteTransform(tr.Wrap.Viewport, tr.State, r);
        var content = Resize.ContentSize(tr.Natural, r);
        var cs = new Vector2(content.X, content.Y);
        if (tr.Rt.sizeDelta != cs) tr.Rt.sizeDelta = cs;
        var scroll = tr.Wrap.Scroll;
        bool h = Resize.ScrollsHorizontally(r), v = Resize.ScrollsVertically(r);
        if (scroll.horizontal != h) scroll.horizontal = h;
        if (scroll.vertical != v) scroll.vertical = v;
        return r;
    }

    /// <summary>
    /// A taller table screen: the row list (the window's child holding the rows' scroll view) is given the extra
    /// height, so no empty area is left below it. Identity puts the game's value back.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void FillTable(Tracked tr, LayoutRecord r)
    {
        var t = tr.Table;
        if (tr.List == null && t.scroll_content_transform != null)
        {
            for (var p = t.scroll_content_transform; p != null && p.parent != null; p = p.parent)
                if (p.parent == tr.Rt) { tr.List = p.GetComponent<LayoutElement>(); break; }
            if (tr.List != null) tr.ListGameFlexible = tr.List.flexibleHeight;
        }
        if (tr.List != null)
        {
            float f = TableFill.ListFlexible(tr.ListGameFlexible, !r.IsIdentity);
            if (tr.List.flexibleHeight != f) tr.List.flexibleHeight = f;
        }
    }

    /// <summary>
    /// The smallest size the window's own layout can fit (-1 = none), read from its layout group, not through
    /// LayoutUtility: that would include the mod's own size override and forbid shrinking back.
    /// </summary>
    /// <summary>
    /// Moves the window back inside the screen (left edge and top bar first) and stops a taller window at the
    /// screen's bottom. Measured from where the window is now, which shows tr.Shown*; the record may differ.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static LayoutRecord KeepOnScreen(Tracked tr, LayoutRecord r)
    {
        if (tr.CanvasRt == null)
        {
            var c = tr.Rt.GetComponentInParent<Canvas>();
            if (c == null || c.rootCanvas == null) return r;
            tr.CanvasRt = c.rootCanvas.transform as RectTransform;
            if (tr.CanvasRt == null) return r;
        }
        var parent = tr.Rt.parent as RectTransform;
        if (parent == null) return r;
        float px = parent.lossyScale.x, py = parent.lossyScale.y, wy = tr.Rt.lossyScale.y;
        if (px < 0.0001f || py < 0.0001f || wy < 0.0001f) return r;
        tr.Rt.GetWorldCorners(corners);
        float left = corners[0].x, bottom = corners[0].y, right = corners[2].x, top = corners[2].y;
        tr.CanvasRt.GetWorldCorners(corners);
        float mx = (r.Dx - tr.ShownDx) * px, my = (r.Dy - tr.ShownDy) * py; // where the record puts it
        float sx = OnScreen.Shift(left + mx, right + mx, corners[0].x, corners[2].x, false);
        float sy = OnScreen.Shift(bottom + my, top + my, corners[0].y, corners[2].y, true);
        float room = (bottom + my + sy - corners[0].y) / wy;
        float dh = HeightRules.LimitToScreen(r.Dh, tr.ShownDh, room);
        if (sx == 0f && sy == 0f && dh == r.Dh) return r;
        return new LayoutRecord(r.Dx + sx / px, r.Dy + sy / py, r.Dw, dh, r.Scale);
    }

    private static KCanvasScaler scaler;

    /// <summary>The game's Interface Scale (Options > Graphics) as a factor; 1 when it cannot be read.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float GameUiScale(Transform t)
    {
        if (scaler == null) scaler = t.GetComponentInParent<KCanvasScaler>();
        if (scaler != null) return scaler.GetUserScale();
        return KPlayerPrefs.HasKey(KCanvasScaler.UIScalePrefKey) ? KPlayerPrefs.GetFloat(KCanvasScaler.UIScalePrefKey) / 100f : 1f;
    }

    /// <summary>
    /// The Attribute Info Screen mod's window moves and resizes itself; only the height and scale set in Options are
    /// put on it each time it opens (its own resize knob still works until then, and its saved size is not touched).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SizeAttributes(KScreen screen)
    {
        var rt = screen.transform as RectTransform;
        if (rt == null) return;
        if (ScaleRules.TryWindowScale(MovableWindowsConfig.ScaleFor(MovableWindowsConfig.Attributes), GameUiScale(rt), out var s))
        {
            var ls = new Vector3(s, s, rt.localScale.z);
            if (rt.localScale != ls) rt.localScale = ls;
        }
        int px = MovableWindowsConfig.HeightFor(MovableWindowsConfig.Attributes);
        float ppu = rt.lossyScale.y;
        if (px <= 0 || ppu < 0.0001f || rt.anchorMin.y != rt.anchorMax.y) return; // its height is not its own to set
        var sd = rt.sizeDelta;
        sd.y = px / ppu;
        if (rt.sizeDelta != sd) rt.sizeDelta = sd;
    }

    private static V2 LayoutMin(Tracked tr) =>
        tr.Group != null ? new V2(tr.Group.minWidth, tr.Group.minHeight) : new V2(-1f, -1f);

    private static bool FitsWidth(Tracked tr) =>
        tr.Fitter != null && tr.Fitter.enabled && tr.Fitter.horizontalFit != ContentSizeFitter.FitMode.Unconstrained;

    private static bool FitsHeight(Tracked tr) =>
        tr.Fitter != null && tr.Fitter.enabled && tr.Fitter.verticalFit != ContentSizeFitter.FitMode.Unconstrained;

    /// <summary>
    /// A window whose own ContentSizeFitter sets its width (or height) is never resized against that fitter: the
    /// extra size goes into a LayoutElement on the window (min or preferred, matching the fitter), on top of what
    /// its layout group asks for. The game's layout then builds the window at that size itself, and content that
    /// grows later still fits. Original values come back when the window is back at its normal size.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SizeOverride(Tracked tr, LayoutRecord r)
    {
        bool fw = FitsWidth(tr), fh = FitsHeight(tr);
        bool need = tr.Group != null && !r.IsIdentity && ((fw && r.Dw > 0f) || (fh && r.Dh != 0f));
        if (!need) { RemoveOverride(tr); return; }
        var le = tr.Override;
        if (le == null)
        {
            le = tr.Rt.GetComponent<LayoutElement>();
            tr.OverrideAdded = le == null;
            if (le == null) le = tr.Rt.gameObject.AddComponent<LayoutElement>();
            tr.OrigMinW = le.minWidth; tr.OrigPrefW = le.preferredWidth; tr.OrigMinH = le.minHeight; tr.OrigPrefH = le.preferredHeight;
            tr.Override = le;
        }
        // the game may set these itself (Schedule sets its height on every opening): that becomes the base
        if (le.minWidth != tr.WrittenMinW) tr.OrigMinW = le.minWidth;
        if (le.preferredWidth != tr.WrittenPrefW) tr.OrigPrefW = le.preferredWidth;
        if (le.minHeight != tr.WrittenMinH) tr.OrigMinH = le.minHeight;
        if (le.preferredHeight != tr.WrittenPrefH) tr.OrigPrefH = le.preferredHeight;
        float minW = tr.OrigMinW, prefW = tr.OrigPrefW, minH = tr.OrigMinH, prefH = tr.OrigPrefH;
        if (fw && r.Dw > 0f)
        {
            if (tr.Fitter.horizontalFit == ContentSizeFitter.FitMode.MinSize) minW = Base(tr.OrigMinW, tr.Group.minWidth) + r.Dw;
            else prefW = Base(tr.OrigPrefW, tr.Group.preferredWidth) + r.Dw;
        }
        if (fh && r.Dh != 0f)
        {
            if (tr.Fitter.verticalFit == ContentSizeFitter.FitMode.MinSize) minH = Math.Max(tr.Group.minHeight, Base(tr.OrigMinH, tr.Group.minHeight) + r.Dh);
            else prefH = Math.Max(tr.Group.minHeight, Base(tr.OrigPrefH, tr.Group.preferredHeight) + r.Dh);
        }
        if (le.minWidth != minW) le.minWidth = minW;
        if (le.preferredWidth != prefW) le.preferredWidth = prefW;
        if (le.minHeight != minH) le.minHeight = minH;
        if (le.preferredHeight != prefH) le.preferredHeight = prefH;
        tr.WrittenMinW = minW; tr.WrittenPrefW = prefW; tr.WrittenMinH = minH; tr.WrittenPrefH = prefH;
    }

    /// <summary>The size the game asks for: its own LayoutElement value when it set one, else the layout group's.</summary>
    private static float Base(float gameValue, float groupValue) => gameValue >= 0f ? gameValue : groupValue;

    private static void RemoveOverride(Tracked tr)
    {
        var le = tr.Override;
        tr.Override = null;
        tr.WrittenMinW = tr.WrittenPrefW = tr.WrittenMinH = tr.WrittenPrefH = float.NaN;
        if (le == null) return;
        if (tr.OverrideAdded) { Destroy(le); return; }
        le.minWidth = tr.OrigMinW; le.preferredWidth = tr.OrigPrefW; le.minHeight = tr.OrigMinH; le.preferredHeight = tr.OrigPrefH;
    }

    /// <summary>
    /// Takes the window out of its parent's layout group (LayoutElement.ignoreLayout), so the game's layout no longer
    /// puts back its size and position. Remembers how it was, for <see cref="Unfree"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Free(Tracked tr)
    {
        if (tr.Rt == null || tr.Freed != null || !LayoutControlled(tr.Rt)) return;
        var le = tr.Rt.GetComponent<LayoutElement>();
        tr.FreedAdded = le == null;
        if (le == null) le = tr.Rt.gameObject.AddComponent<LayoutElement>();
        tr.FreedWasIgnoring = le.ignoreLayout;
        le.ignoreLayout = true;
        tr.Freed = le;
    }

    /// <summary>Gives the window back to its parent's layout group, exactly as it was.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Unfree(Tracked tr)
    {
        var le = tr.Freed;
        tr.Freed = null;
        if (le == null) return;
        if (tr.FreedAdded) Destroy(le);
        else le.ignoreLayout = tr.FreedWasIgnoring;
    }

    /// <param name="fitW">The window's own fitter sets the width: never written here (see SizeOverride). The tracker
    /// is shown the width it expects, so the fitter's changes never re-base the other values (no runaway).</param>
    private static void WriteTransform(RectTransform rt, TrackState state, LayoutRecord r, bool fitW = false, bool fitH = false)
    {
        Vector2 p = rt.anchoredPosition, s = rt.sizeDelta, pv = rt.pivot;
        Vector3 ls = rt.localScale;
        var cur = new V2(fitW && state.HasWritten ? state.WrittenSize.X : s.x, fitH && state.HasWritten ? state.WrittenSize.Y : s.y);
        if (!state.Resolve(new V2(p.x, p.y), cur, ls.x, new V2(pv.x, pv.y), r, out var pos, out var size, out var scale))
            return;
        rt.anchoredPosition = new Vector2(pos.X, pos.Y);
        var sd = new Vector2(fitW ? s.x : size.X, fitH ? s.y : size.Y);
        if (rt.sizeDelta != sd) rt.sizeDelta = sd;
        float ratio = ls.x != 0f ? ls.y / ls.x : 1f; // keep a non-uniform scale's shape
        rt.localScale = new Vector3(scale, scale * ratio, ls.z);
    }

    /// <summary>Puts a viewport in the window's place and the window inside it at its natural size.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Wrap(Tracked tr, LayoutRecord r)
    {
        var w = tr.Rt;
        var p = w.parent as RectTransform;
        if (p == null) return false;
        WriteTransform(w, tr.State, r.WithSize(Math.Max(0f, r.Dw), Math.Max(0f, r.Dh))); // learn the game's values first
        if (!tr.State.HasBase) return false;
        tr.Natural = Resize.NaturalSize(new V2(w.rect.width, w.rect.height), new V2(w.sizeDelta.x, w.sizeDelta.y), tr.State.BaseSize);

        var link = w.gameObject.AddComponent<WrapLink>();
        link.Detaching = true;
        var vgo = new GameObject(ScrollWrap.ViewportName, typeof(RectTransform));
        var v = (RectTransform)vgo.transform;
        v.SetParent(p, false);
        v.SetSiblingIndex(w.GetSiblingIndex());
        v.anchorMin = w.anchorMin; v.anchorMax = w.anchorMax; v.pivot = w.pivot;
        v.anchoredPosition = w.anchoredPosition; v.sizeDelta = w.sizeDelta;
        v.localScale = w.localScale; v.localRotation = w.localRotation;
        link.OrigAnchorMin = w.anchorMin; link.OrigAnchorMax = w.anchorMax; link.OrigPivot = w.pivot;

        w.SetParent(v, false);
        w.anchorMin = new Vector2(0f, 1f); w.anchorMax = new Vector2(0f, 1f); w.pivot = new Vector2(0f, 1f);
        w.anchoredPosition = Vector2.zero;
        w.localScale = Vector3.one; // the viewport carries the scale now
        var content = Resize.ContentSize(tr.Natural, r);
        w.sizeDelta = new Vector2(content.X, content.Y);
        ScrollWrap.Build(link, v, w);
        link.Viewport = v;
        link.Detaching = false;
        tr.Wrap = link;
        return true;
    }

    /// <summary>Puts the window back into its parent, in the viewport's place, and removes the viewport.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Unwrap(Tracked tr)
    {
        var link = tr.Wrap;
        tr.Wrap = null;
        if (link == null) return;
        link.Detaching = true;
        var v = link.Viewport;
        var w = tr.Rt;
        if (v != null && w != null)
        {
            var p = v.parent;
            int idx = v.GetSiblingIndex();
            w.SetParent(p, false);
            w.SetSiblingIndex(idx);
            w.anchorMin = link.OrigAnchorMin; w.anchorMax = link.OrigAnchorMax; w.pivot = link.OrigPivot;
            w.anchoredPosition = v.anchoredPosition; w.sizeDelta = v.sizeDelta; w.localScale = v.localScale;
            Destroy(v.gameObject);
        }
        Destroy(link);
    }

    /// <summary>The game moved a wrapped window to another parent: give up the viewport, start tracking afresh.</summary>
    internal static void WrapBroken(WrapLink link)
    {
        var m = Instance;
        if (link == null) return;
        link.Detaching = true;
        var w = link.transform as RectTransform;
        if (w != null) { w.anchorMin = link.OrigAnchorMin; w.anchorMax = link.OrigAnchorMax; w.pivot = link.OrigPivot; }
        if (link.Viewport != null) Destroy(link.Viewport.gameObject);
        Destroy(link);
        if (m == null) return;
        string found = null;
        foreach (var kv in m.tracked) if (kv.Value.Wrap == link) { found = kv.Key; break; }
        if (found != null && w != null) m.tracked[found] = NewTracked(w);
        if (m.dragging && found == m.dragKey) m.dragging = false;
    }

    /// <summary>Options "Reset all": every window this session has touched goes back to the game's own layout.</summary>
    public static void RestoreAllWindows()
    {
        var m = Instance;
        if (m == null) return;
        foreach (var tr in m.tracked.Values)
        {
            try { if (tr.Rt != null) ApplyRecord(tr, LayoutRecord.Identity); }
            catch (Exception e) { Safe.Log("RestoreAllWindows", e); }
        }
        m.tracked.Clear();
        m.dragging = false;
        m.armed = false;
    }

    // ---- finding the window under the mouse ----------------------------------------------------------------

    /// <summary>
    /// The window under a screen point, or null. <paramref name="ownFirst"/>: the topmost thing there is the mod's own
    /// icon/overlay; <paramref name="hit"/>: the topmost game object (the window is found from it).
    /// </summary>
    private RectTransform Pick(Vector2 screenPos, out bool ownFirst, out Transform hit)
    {
        hit = FirstGameHit(screenPos, out ownFirst);
        if (hit == null) return null;
        BuildChain(hit);
        int idx = TargetPicker.Pick(chain);
        return idx < 0 ? null : chainRts[idx];
    }

    /// <summary>The topmost UI object of the game at a screen point (the mod's own icons and overlay skipped).</summary>
    private Transform FirstGameHit(Vector2 screenPos, out bool ownFirst)
    {
        ownFirst = false;
        Transform hit = null;
        var es = UnityEngine.EventSystems.EventSystem.current;
        if (es == null) return null;
        if (probe == null || probeSystem != es) { probe = new PointerEventData(es); probeSystem = es; }
        probe.position = screenPos;
        hits.Clear();
        es.RaycastAll(probe, hits);
        var own = overlay.transform;
        for (int i = 0; i < hits.Count; i++)
        {
            var go = hits[i].gameObject;
            if (go == null) continue;
            if (go.transform.IsChildOf(own)) { if (hit == null) ownFirst = true; continue; }
            hit = go.transform;
            break;
        }
        hits.Clear();
        return hit;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void BuildChain(Transform hit)
    {
        chain.Clear();
        chainRts.Clear();
        var c = hit.GetComponentInParent<Canvas>();
        var root = c != null ? c.rootCanvas : null;
        if (root == null) return;
        bool world = root.renderMode == RenderMode.WorldSpace;
        var cam = CameraOf(root);
        for (var t = hit; t != null; t = t.parent)
        {
            var rt = t as RectTransform;
            if (rt == null) break;
            bool isCanvas = t == root.transform;
            bool ours = t.name == ScrollWrap.ViewportName; // never "the window": the window is inside it
            ScreenRect(rt, cam, out float x0, out float y0, out float x1, out float y1);
            bool full = TargetPicker.IsFullScreen(x1 - x0, y1 - y0, Screen.width, Screen.height);
            var ks = t.GetComponent<KScreen>();
            bool allowed = ks != null && ScreenFilter.IsAllowed(ks.GetType().Name);
            if (allowed) full = false; // an allowed window is never a backdrop, however big: it is what moves
            chain.Add(new NodeInfo(allowed, full, ours || (!allowed && LayoutControlled(rt)), isCanvas || world));
            chainRts.Add(rt);
            if (isCanvas) break;
        }
    }

    /// <summary>
    /// Something between the clicked object and the window reacts to clicks or drags itself (button, toggle,
    /// slider, text field, scroll list). KScreen's own empty drag handlers do not count.
    /// </summary>
    private bool IsInteractive(Transform hit, RectTransform window)
    {
        for (var t = hit; t != null; t = t.parent)
        {
            t.GetComponents(comps);
            for (int i = 0; i < comps.Count; i++)
            {
                var c = comps[i];
                if (c == null || c is KScreen) continue;
                if (c is IPointerClickHandler || c is IPointerDownHandler || c is IBeginDragHandler || c is IDragHandler)
                {
                    comps.Clear();
                    return true;
                }
            }
            if (t == window) break;
        }
        comps.Clear();
        return false;
    }

    /// <summary>The object that shows the window on screen: its scroll viewport if it has one, else the window.</summary>
    private static RectTransform Outer(RectTransform rt)
    {
        if (rt == null) return null;
        var p = rt.parent as RectTransform;
        return p != null && p.name == ScrollWrap.ViewportName ? p : rt;
    }

    private static Camera CameraOf(Canvas root) =>
        root == null || root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;

    private static Camera CameraFor(RectTransform rt)
    {
        var c = rt.GetComponentInParent<Canvas>();
        return CameraOf(c != null ? c.rootCanvas : null);
    }

    /// <summary>The game's UI scale (its canvas scaler sets the root canvas' scale factor).</summary>
    private static float UiScale(RectTransform rt)
    {
        var c = rt.GetComponentInParent<Canvas>();
        return c != null ? c.rootCanvas.scaleFactor : 1f;
    }

    private static bool LayoutControlled(RectTransform rt)
    {
        var p = rt.parent;
        if (p == null) return false;
        var lg = p.GetComponent<LayoutGroup>();
        if (lg == null || !lg.enabled) return false;
        var le = rt.GetComponent<LayoutElement>();
        return le == null || !le.ignoreLayout;
    }

    private void ScreenRect(RectTransform rt, Camera cam, out float x0, out float y0, out float x1, out float y1)
    {
        rt.GetWorldCorners(worldCorners);
        x0 = y0 = float.MaxValue; x1 = y1 = float.MinValue;
        for (int i = 0; i < 4; i++)
        {
            Vector2 p = cam == null ? (Vector2)worldCorners[i] : RectTransformUtility.WorldToScreenPoint(cam, worldCorners[i]);
            if (p.x < x0) x0 = p.x;
            if (p.y < y0) y0 = p.y;
            if (p.x > x1) x1 = p.x;
            if (p.y > y1) y1 = p.y;
        }
    }

    /// <summary>Path from the scene root, without the mod's own viewport objects.</summary>
    private string KeyOf(Transform t)
    {
        names.Clear();
        for (; t != null; t = t.parent)
            if (t.name != ScrollWrap.ViewportName) names.Add(t.name);
        names.Reverse();
        return PathKey.Build(names);
    }

    // ---- icon and outline -------------------------------------------------------------------------------------

    private void CoverWindow(GameObject cover, RectTransform window)
    {
        if (window == null) return;
        ScreenRect(window, CameraFor(window), out float x0, out float y0, out float x1, out float y1);
        var rt = (RectTransform)cover.transform;
        var p = new Vector2(x0, y0);
        var s = new Vector2(x1 - x0, y1 - y0);
        if (rt.anchoredPosition != p) rt.anchoredPosition = p;
        if (rt.sizeDelta != s) rt.sizeDelta = s;
    }


    private void SetOutline(RectTransform target)
    {
        if (target == null)
        {
            if (!outlineShown) return;
            for (int i = 0; i < 4; i++) Hide(edges[i]);
            outlineShown = false;
            return;
        }
        ScreenRect(target, CameraFor(target), out float x0, out float y0, out float x1, out float y1);
        float w = x1 - x0, h = y1 - y0;
        Place(edges[0], x0, y1 - EdgeWidth, w, EdgeWidth); // top
        Place(edges[1], x0, y0, w, EdgeWidth);              // bottom
        Place(edges[2], x0, y0, EdgeWidth, h);              // left
        Place(edges[3], x1 - EdgeWidth, y0, EdgeWidth, h);  // right
        outlineShown = true;
    }

    private static void Hide(Image img)
    {
        if (img.gameObject.activeSelf) img.gameObject.SetActive(false);
    }

    private static void Place(Image img, float x, float y, float w, float h)
    {
        var rt = img.rectTransform;
        var p = new Vector2(x, y);
        var s = new Vector2(w, h);
        if (rt.anchoredPosition != p) rt.anchoredPosition = p;
        if (rt.sizeDelta != s) rt.sizeDelta = s;
        if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
    }

    // ---- gestures -------------------------------------------------------------------------------------------

    /// <summary>Starts a move, resize or scale of a window from a screen point. False if it cannot start.</summary>
    internal bool BeginGesture(Gesture g, RectTransform rt, Vector2 pressScreen)
    {
        if (dragging || rt == null || g == Gesture.None) return false;
        var key = KeyOf(rt);
        if (key == null) return false;
        var tr = Track(key, rt);
        Apply(key, tr); // learn the game's own values before changing anything
        var outer = Outer(rt);
        var parent = outer.parent as RectTransform;
        if (parent == null) return false;
        var cam = CameraFor(outer);
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, pressScreen, cam, out startLocal)) return false;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, pressScreen + new Vector2(100f, 100f), cam, out var far)) return false;
        unitsPerPixel = LayoutMath.UnitsPerPixel(new V2(startLocal.x, startLocal.y), new V2(far.x, far.y));
        if (!WindowLayouts.Store.TryGet(key, out startRecord)) startRecord = LayoutRecord.Identity;
        startScreen = pressScreen;
        startSize = new V2(outer.rect.width, outer.rect.height);
        gesture = g; dragRt = rt; dragCam = cam; dragKey = key;
        dragging = true; framesWithoutButton = 0;
        return true;
    }

    // ---- self-test hooks (SelfTest only) --------------------------------------------------------------------

    /// <summary>A whole drag in one go, through the same code a mouse drag uses.</summary>
    internal bool TestGesture(Gesture g, RectTransform rt, Vector2 delta)
    {
        var outer = Outer(rt);
        ScreenRect(outer, CameraFor(outer), out float x0, out float y0, out float x1, out float y1);
        var from = new Vector2(x0 + (x1 - x0) * 0.3f, y1 - 10f);
        if (!BeginGesture(g, rt, from)) return false;
        DragGesture(from + delta);
        EndGesture();
        return true;
    }

    /// <summary>What a press on the left part of the window's top bar would hit.</summary>
    internal string TestTopBar(RectTransform rt)
    {
        var outer = Outer(rt);
        ScreenRect(outer, CameraFor(outer), out float x0, out float y0, out float x1, out float y1);
        float strip = Interaction.Scaled(Interaction.TopBarHeight, UiScale(outer));
        var p = new Vector2(x0 + (x1 - x0) * 0.3f, y1 - strip * 0.5f);
        var picked = Pick(p, out bool own, out Transform hit);
        bool inBar = Interaction.InTopBar(new V2(p.x, p.y), x0, y0, x1, y1, strip);
        bool interactive = picked != null && IsInteractive(hit, picked);
        return "picked " + (picked == null ? "nothing" : picked.name) + ", hit " + (hit == null ? "nothing" : hit.name)
            + ", in bar " + inBar + ", on a control " + interactive + ", would move "
            + (picked == rt && Interaction.StartsMove(Interaction.Left, inBar, interactive, own, false));
    }

    internal string TestRecord(RectTransform rt)
    {
        var key = KeyOf(rt);
        if (key == null || !WindowLayouts.Store.TryGet(key, out var r)) return "no layout";
        return "layout d(" + r.Dx.ToString("0") + "," + r.Dy.ToString("0") + ") size+(" + r.Dw.ToString("0") + "," + r.Dh.ToString("0") + ") scale " + r.Scale.ToString("0.##");
    }

    /// <summary>Alt + left-drag resizes, Alt + right-drag scales the window under the press.</summary>
    internal void BeginScale(int button, Vector2 pressScreen) =>
        BeginGesture(Interaction.AltGesture(button), Pick(pressScreen, out _, out _), pressScreen);

    internal bool IsDragging(Gesture g) => dragging && gesture == g;

    internal void DragGesture(Vector2 position)
    {
        if (!dragging) return;
        if (dragRt == null) { dragging = false; armed = false; return; } // the window closed mid-drag
        var outer = Outer(dragRt);
        var d = LayoutMath.DragDelta(new V2(startScreen.x, startScreen.y), new V2(position.x, position.y), unitsPerPixel);
        LayoutRecord r;
        switch (gesture)
        {
            case Gesture.Move: r = LayoutMath.Move(startRecord, d); break;
            case Gesture.Stretch: r = LayoutMath.Stretch(startRecord, d, outer.localScale.x, startSize); break;
            case Gesture.Scale: r = LayoutMath.ScaleBy(startRecord, new V2(position.x - startScreen.x, position.y - startScreen.y)); break;
            default: return;
        }
        WindowLayouts.Store.Set(dragKey, ApplyRecord(Track(dragKey, dragRt), r)); // what is shown is what is saved
    }

    internal void EndGesture()
    {
        armed = false;
        if (!dragging) return;
        dragging = false;
        try
        {
            if (dragRt != null) KeepReachable(dragKey, dragRt, dragCam);
            WindowLayouts.Save();
        }
        finally
        {
            dragRt = null; dragKey = null; hoverTarget = null;
        }
    }

    /// <summary>After a gesture: the title bar stays on screen and part of the window stays visible.</summary>
    private void KeepReachable(string key, RectTransform rt, Camera cam)
    {
        var outer = Outer(rt);
        var parent = outer.parent as RectTransform;
        if (parent == null) return;
        ScreenRect(outer, cam, out float x0, out float y0, out float x1, out float y1);
        var c = LayoutMath.KeepOnScreen(x0, y0, x1, y1, Screen.width, Screen.height);
        if (c.X == 0f && c.Y == 0f) return;
        var p0 = new Vector2((x0 + x1) * 0.5f, (y0 + y1) * 0.5f);
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, p0, cam, out var l0)) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, p0 + new Vector2(c.X, c.Y), cam, out var l1)) return;
        if (!WindowLayouts.Store.TryGet(key, out var r)) r = LayoutRecord.Identity;
        WindowLayouts.Store.Set(key, LayoutMath.Move(r, new V2(l1.x - l0.x, l1.y - l0.y)));
        Apply(key, Track(key, rt));
    }

    // ---- errors -------------------------------------------------------------------------------------------

    /// <summary>Logs once per distinct error; after too many the mover switches itself off and leaves the UI alone.</summary>
    internal void Fail(string where, Exception e)
    {
        Safe.Log(where, e);
        dragging = false;
        armed = false;
        if (++errors < MaxErrors) return;
        try { if (overlay != null) overlay.SetActive(false); } catch { }
        enabled = false;
        Safe.Info("too many errors: window moving is off until the game restarts");
    }

    internal static WindowMover Usable()
    {
        var m = Instance;
        return m != null && m.enabled ? m : null;
    }
}

/// <summary>The invisible Alt blocker's mouse handler: Alt + right-drag scales. Every callback is guarded.</summary>
public sealed class AltOverlay : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public void OnBeginDrag(PointerEventData e)
    {
        var m = WindowMover.Usable();
        if (m == null || e == null) return;
        try { m.BeginScale((int)e.button, e.pressPosition); }
        catch (Exception ex) { m.Fail("BeginDrag", ex); }
    }

    public void OnDrag(PointerEventData e)
    {
        var m = WindowMover.Usable();
        if (m == null || e == null) return;
        try { if (m.IsDragging(Gesture.Scale) || m.IsDragging(Gesture.Stretch)) m.DragGesture(e.position); }
        catch (Exception ex) { m.Fail("Drag", ex); }
    }

    public void OnEndDrag(PointerEventData e)
    {
        var m = WindowMover.Usable();
        if (m == null) return;
        try { if (m.IsDragging(Gesture.Scale) || m.IsDragging(Gesture.Stretch)) m.EndGesture(); }
        catch (Exception ex) { m.Fail("EndDrag", ex); }
    }
}

