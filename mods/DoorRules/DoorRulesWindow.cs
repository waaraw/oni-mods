using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DoorRulesCore;
using PeterHan.PLib.UI;
using TMPro;
using UnityEngine;

/// <summary>
/// Separate "Door Rules" window, shown left of the game's door panel (the "Options" side screen) while a door with
/// DoorRules is selected. It does not change the game's own panels.
/// A KScreen on the game's UI canvas: clicks stay in it, mouse wheel over it does not zoom, typing in its field
/// does not trigger hotkeys (PLib text field). Built with PLib UI (Klei fonts, colours and controls).
/// Created by <see cref="DetailsScreenPatch"/>. Every callback is wrapped: an error is logged once and leaves the
/// door's settings unchanged; after repeated errors the window stays hidden for the session.
/// </summary>
public class DoorRulesWindow : KScreen
{
    private const float Width = 330f;  // canvas units (the game's panels are about this wide)
    private const float Gap = 6f;      // canvas units between the game's panel and this window
    private const int MaxErrors = 5;
    private const float LabelWidth = 70f; // fits "Forbidden" in the game font

    private static readonly System.Reflection.FieldInfo SideScreenField =
        HarmonyLib.AccessTools.Field(typeof(DetailsScreen), "sideScreen"); // private; null after a rename = no side screen

    private DoorRules target;
    private KSelectable lastSelected;
    private GameObject content;
    private int errors;
    private readonly Vector3[] corners = new Vector3[4];
    private GameObject faultLabel, attrValue, minField, reqTraitValue, forbTraitValue, skillValue;
    private List<ChoiceItem> attrs, traits, skills; // dropdown entries, None first (RulesForm.BuildChoices)
    private RuleCategories categories = RuleCategories.All;
    private TextStyleSetting body, muted, bar, value;

    /// <summary>Creates the window as a sibling of the game's details panel (same canvas, same scale).</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Create(DetailsScreen details)
    {
        var host = new GameObject("DoorRulesWindow", typeof(RectTransform));
        host.transform.SetParent(details.transform.parent, false);
        var rt = (RectTransform)host.transform;
        rt.pivot = new Vector2(1f, 0f);
        rt.sizeDelta = Vector2.zero;
        var w = host.AddComponent<DoorRulesWindow>();
        w.activateOnSpawn = true;   // joins the game's screen stack (input handling)
        w.ConsumeMouseScroll = true; // mouse wheel over the window does not zoom the camera
    }

    protected override void OnPrefabInit()
    {
        base.OnPrefabInit();
        try
        {
            BuildUi();
            content.SetActive(false);
        }
        catch (Exception e) { Fail("Build", e); }
    }

    // One window: a reference compare per frame; work only when the selection changes.
    private void LateUpdate()
    {
        if (errors >= MaxErrors || content == null) return;
        try
        {
            var sel = SelectTool.Instance != null ? SelectTool.Instance.selected : null;
            if (sel != lastSelected)
            {
                lastSelected = sel;
                target = sel != null ? sel.GetComponent<DoorRules>() : null;
                if (target != null) Refresh();
            }
            else if (target != null && target.ChangeStamp != shownStamp)
                Refresh(); // changed elsewhere, e.g. Copy Settings pasted onto the selected door (one int compare)
            RectTransform anchor = null;
            bool show = target != null && Anchor(out anchor);
            if (content.activeSelf != show) content.SetActive(show);
            if (show) Dock(anchor);
        }
        catch (Exception e) { Fail("Update", e); }
    }

    // The game's door panel: the "Options" side screen when open, otherwise the details panel itself.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Anchor(out RectTransform anchor)
    {
        anchor = null;
        var ds = DetailsScreen.Instance;
        if (ds == null || !ds.gameObject.activeInHierarchy) return false;
        var side = SideScreenField != null ? SideScreenField.GetValue(ds) as GameObject : null;
        anchor = (side != null && side.activeInHierarchy ? side.transform : ds.transform) as RectTransform;
        return anchor != null;
    }

    // Left of the anchor, bottoms aligned (this object's pivot is its bottom-right corner).
    private void Dock(RectTransform anchor)
    {
        anchor.GetWorldCorners(corners); // 0 = bottom-left
        float gap = Gap * transform.lossyScale.x;
        var pos = new Vector3(corners[0].x - gap, corners[0].y, corners[0].z);
        if (transform.position != pos) transform.position = pos; // unchanged: no write, so the canvas is not dirtied every frame
        // Logged once both sizes are known: right after a selection the game has not laid the panels out yet.
        if (!loggedDock && content != null && ((RectTransform)content.transform).rect.width > 0f
            && corners[2].x - corners[0].x > 0f)
        {
            loggedDock = true; // once per session, for Player.log review
            var crt = (RectTransform)content.transform;
            Safe.Info("window docked left of " + anchor.name + " (bottom-left " + corners[0] + ", top-right " + corners[2]
                      + "), window size " + crt.rect.size + " x scale " + transform.lossyScale.x
                      + ", screen " + Screen.width + "x" + Screen.height);
        }
    }

    private bool loggedDock;
    private GameObject overrideBox;
    private int shownStamp; // the selected door's ChangeStamp when the window last showed it

    private void Fail(string what, Exception e)
    {
        Safe.Log("Window." + what, e);
        if (++errors >= MaxErrors && content != null) content.SetActive(false);
    }

    // ---- building ------------------------------------------------------------------------------------------
    // Every control calls one DoorRulesCore.RulesForm method (unit-tested); this class only builds and shows.

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void BuildUi()
    {
        categories = DoorRulesConfig.Categories; // Mods screen Options: which rule types are offered
        var pal = ThemePalette.Oni;
        body = PUITuning.Fonts.TextDarkStyle;
        muted = PUITuning.Fonts.TextDarkStyle.DeriveStyle(newColor: GameUiColor(pal.MutedText));
        bar = PUITuning.Fonts.UILightStyle.DeriveStyle(style: FontStyles.Bold);
        value = PUITuning.Fonts.TextDarkStyle.DeriveStyle(style: FontStyles.Bold);
        EnsureLists(); // dropdown contents (Db is ready: the details panel is created in the game scene)

        var root = new PPanel("DoorRulesRoot")
        {
            Direction = PanelDirection.Vertical,
            Alignment = TextAnchor.UpperLeft,
            Spacing = 8,                            // airy layout
            Margin = new RectOffset(12, 12, 10, 12),
            FlexSize = Vector2.right,
            BackColor = PUITuning.Colors.BackgroundLight,
        };

        // PLib labels do not wrap: keep lines short or the window widens.
        root.AddChild(Note("Passing a rule: access both ways.\nFailing: the door's default access.\nAll None = normal door."));
        var overrideCheck = new PCheckBox("OverrideDefault")
        {
            Text = "Rules override door default",
            ToolTip = "Ticked: Duplicants failing a rule are blocked,\neven if the door's default lets them pass.",
            OnChecked = (src, state) => Guard("OverrideDefault", () =>
            {
                RulesForm.SetOverrideDefault(target, state == PCheckBox.STATE_UNCHECKED);
                PCheckBox.SetCheckState(src, target.OverrideDefault ? PCheckBox.STATE_CHECKED : PCheckBox.STATE_UNCHECKED);
            }),
        }.SetKleiBlueStyle();      // the game's checkbox look, as in PLib's Options dialog
        overrideCheck.TextStyle = body; // dark text on the white body
        root.AddChild(overrideCheck.AddOnRealize(go => overrideBox = go));
        // Shown only after repeated errors.
        var faultRow = new PPanel("Fault") { Direction = PanelDirection.Horizontal, Spacing = 8, FlexSize = Vector2.right, Alignment = TextAnchor.MiddleLeft };
        faultRow.AddChild(new PLabel { Text = "Rules paused after errors.\nSee Player.log.", TextStyle = muted, FlexSize = Vector2.right });
        faultRow.AddChild(new PButton("Retry")
        {
            Text = "Retry",
            TextStyle = PUITuning.Fonts.UILightStyle.DeriveStyle(size: PUITuning.Fonts.UILightStyle.fontSize - 2),
            Sprite = RetryIcon(),
            SpriteSize = new Vector2(14f, 14f),
            Margin = new RectOffset(8, 8, 3, 3),
            ToolTip = "Clear the paused state and apply the rules again.",
            OnClick = src => Guard("Retry", () => { target.Retry(); Refresh(); }),
        }.SetKleiBlueStyle());
        root.AddChild(faultRow.AddOnRealize(go => faultLabel = go));

        if (categories.Attribute)
        {
            root.AddChild(SectionBar("Attribute"));
            // One line: [attribute v]  Min [value]
            root.AddChild(Dropdown(null, attrs, go => attrValue = go, c =>
                {
                    if (RulesForm.SelectAttribute(target, c) && minField != null) SetField(minField, NumberInput.Format(target.MinValue));
                })
                .AddChild(new PLabel { Text = "Min", TextStyle = body, Margin = new RectOffset(4, 0, 0, 0) })
                .AddChild(new PTextField("MinValue")
                {
                    Text = "0",
                    MinWidth = 50,
                    MaxLength = 12,
                    Type = PTextField.FieldType.Text, // Text, not Float: "1,5" must be accepted (NumberInput)
                    TextStyle = body,
                    TextAlignment = TextAlignmentOptions.Right,
                    ToolTip = "Minimum value of the attribute. Accepts 1.5 and 1,5.",
                    OnTextChanged = (src, text) => Guard("MinValue", () => SetField(src, RulesForm.CommitMinText(target, text))),
                }.AddOnRealize(go => minField = go))
                .AddChild(InvertBox("Attribute", RuleInvert.Attribute, "Ticked: Duplicants BELOW the minimum pass.")));
        }
        if (categories.Traits)
        {
            root.AddChild(SectionBar("Traits"));
            root.AddChild(Dropdown("Required", traits, go => reqTraitValue = go, c => RulesForm.SelectRequiredTrait(target, c))
                .AddChild(InvertBox("RequiredTrait", RuleInvert.RequiredTrait, "Ticked: Duplicants WITHOUT this trait pass.")));
            root.AddChild(Dropdown("Forbidden", traits, go => forbTraitValue = go, c => RulesForm.SelectForbiddenTrait(target, c))
                .AddChild(InvertBox("ForbiddenTrait", RuleInvert.ForbiddenTrait, "Ticked: only Duplicants WITH this trait pass.")));
        }
        if (categories.Skill)
        {
            root.AddChild(SectionBar("Skill"));
            root.AddChild(Dropdown(null, skills, go => skillValue = go, c => RulesForm.SelectSkill(target, c))
                .AddChild(InvertBox("Skill", RuleInvert.Skill, "Ticked: Duplicants who have NOT learned this skill pass.")));
        }
        if (!categories.AnyEnabled)
            root.AddChild(Note("All rule types are switched off in\nMods > Door Rules > Options."));


        // Window = title bar (like the game's "Options" header) + body, white, fixed width, height fits content.
        var window = new PPanel("DoorRulesFrame")
        {
            Direction = PanelDirection.Vertical,
            Alignment = TextAnchor.UpperLeft,
            FlexSize = Vector2.right,
            BackColor = PUITuning.Colors.BackgroundLight,
        };
        window.AddChild(new PLabel("Title")
        {
            Text = "Door Rules",
            TextStyle = PUITuning.Fonts.UILightStyle.DeriveStyle(size: PUITuning.Fonts.UILightStyle.fontSize + 2, style: FontStyles.Bold),
            BackColor = PUITuning.Colors.ButtonPinkStyle.inactiveColor,
            FlexSize = Vector2.right,
            TextAlignment = TextAnchor.MiddleLeft,
            Margin = new RectOffset(12, 12, 8, 8),
        });
        window.AddChild(root);

        content = window.AddTo(gameObject);
        var crt = (RectTransform)content.transform;
        crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1f, 0f); // grows up and left from the dock point
        crt.anchoredPosition = Vector2.zero;
        content.SetMinUISize(new Vector2(Width, 0f));
        PUIElements.AddSizeFitter(content, true);
    }

    private IUIComponent SectionBar(string title)
    {
        var p = new PPanel(title)
        {
            Direction = PanelDirection.Horizontal,
            Alignment = TextAnchor.MiddleLeft,
            FlexSize = Vector2.right,
            Margin = new RectOffset(8, 6, 5, 5),
            BackColor = PUITuning.Colors.ButtonPinkStyle.inactiveColor, // the game's header pink (like "Timer")
        };
        p.AddChild(new PLabel { Text = title, TextStyle = bar, FlexSize = Vector2.right, TextAlignment = TextAnchor.MiddleLeft });
        return p;
    }

    private IUIComponent Note(string text) => new PLabel { Text = text, TextStyle = muted };

    // "Invert" checkbox at the end of a rule's row. The checkbox shows the door's state after every click.
    private IUIComponent InvertBox(string name, RuleInvert rule, string tip)
    {
        var box = new PCheckBox("Invert" + name)
        {
            Text = "Invert",
            ToolTip = tip,
            OnChecked = (src, state) => Guard("Invert " + name, () =>
            {
                RulesForm.SetInvert(target, rule, state == PCheckBox.STATE_UNCHECKED);
                PCheckBox.SetCheckState(src, RulesForm.IsInverted(target, rule) ? PCheckBox.STATE_CHECKED : PCheckBox.STATE_UNCHECKED);
            }),
        }.SetKleiBlueStyle();
        box.TextStyle = body;
        return box.AddOnRealize(go => invertBoxes[rule] = go);
    }

    private readonly Dictionary<RuleInvert, GameObject> invertBoxes = new Dictionary<RuleInvert, GameObject>();

    private const int RowsShown = 12;

    // [label?] [dropdown].
    // The game's own dropdown style (PLib PComboBox).
    private PPanel Dropdown(string label, List<ChoiceItem> choices, PUIDelegates.OnRealize realize, Action<ChoiceItem> select)
    {
        var row = new PPanel { Direction = PanelDirection.Horizontal, Spacing = 8, Margin = new RectOffset(0, 0, 2, 2), FlexSize = Vector2.right, Alignment = TextAnchor.MiddleLeft };
        // fixed label width: "Required" and "Forbidden" dropdowns line up and get the same width
        if (label != null) row.AddChild(new PLabel { Text = label, TextStyle = body, TextAlignment = TextAnchor.MiddleLeft }
            .AddOnRealize(go => go.SetMinUISize(new Vector2(LabelWidth, 0f))));
        var entries = Entries(choices);
        row.AddChild(new PComboBox<Choice>("Value")
        {
            Content = entries,
            InitialItem = entries[0],
            FlexSize = Vector2.right,
            MaxRowsShown = RowsShown,
            MinWidth = 120,
            TextAlignment = TextAnchor.MiddleLeft,
            ToolTip = "Click to choose",
            OnOptionSelected = (src, choice) => Guard("Select " + (label ?? "value"), () => select(choice?.Item)),
        }.SetKleiBlueStyle().AddOnRealize(go => { realize(go); HookPlacement(go); }));
        return row;
    }

    // The window sits at the bottom of the screen, so a list opened downward can run off it. PLib opens the list in
    // the box's own click handler; this one is added after it, so the list is already open and sized here.
    private void HookPlacement(GameObject combo)
    {
        var button = combo != null ? combo.GetComponent<KButton>() : null;
        if (button != null) button.onClick += () => Guard("Dropdown placement", () => PlaceList(combo));
    }

    private readonly Vector3[] boxCorners = new Vector3[4];

    // Opens the list upward when it does not fit below the box (screen pixels: the game's UI canvas is an overlay).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void PlaceList(GameObject combo)
    {
        var list = combo.transform.Find("PullDown") as RectTransform; // PLib's name for the list
        if (list == null || !list.gameObject.activeSelf) return; // the click closed it
        ((RectTransform)combo.transform).GetWorldCorners(boxCorners); // 0 = bottom-left, 1 = top-left
        float height = list.rect.height * list.lossyScale.y;
        bool up = DropdownPlacement.OpensUpward(boxCorners[0].y, Screen.height - boxCorners[1].y, height);
        float edge = up ? 1f : 0f; // PLib default: list hangs from the box's bottom edge (pivot at its top)
        list.anchorMin = new Vector2(list.anchorMin.x, edge);
        list.anchorMax = new Vector2(list.anchorMax.x, edge);
        list.pivot = new Vector2(list.pivot.x, up ? 0f : 1f);
    }

    /// <summary>Adapter: the game's dropdown needs IListableOption; the logic uses DoorRulesCore.ChoiceItem.</summary>
    private sealed class Choice : IListableOption
    {
        public readonly ChoiceItem Item;
        public Choice(ChoiceItem item) { Item = item; }
        public string GetProperName() => Item.Name;
    }

    private readonly Dictionary<List<ChoiceItem>, List<Choice>> entryCache = new Dictionary<List<ChoiceItem>, List<Choice>>();

    private List<Choice> Entries(List<ChoiceItem> choices)
    {
        if (entryCache.TryGetValue(choices, out var list)) return list;
        list = new List<Choice>(choices.Count);
        foreach (var c in choices) list.Add(new Choice(c));
        entryCache[choices] = list;
        return list;
    }

    // ---- refreshing ----------------------------------------------------------------------------------------

    private void Refresh()
    {
        if (target == null) return;
        shownStamp = target.ChangeStamp;
        if (faultLabel != null) faultLabel.SetActive(target.Faulted);
        Show(attrValue, attrs, target.MinAttribute);
        Show(reqTraitValue, traits, target.RequiredTrait);
        Show(forbTraitValue, traits, target.ForbiddenTrait);
        Show(skillValue, skills, target.RequiredSkill);
        if (minField != null) SetField(minField, NumberInput.Format(target.MinValue));
        if (overrideBox != null)
            PCheckBox.SetCheckState(overrideBox, target.OverrideDefault ? PCheckBox.STATE_CHECKED : PCheckBox.STATE_UNCHECKED);
        foreach (var kv in invertBoxes)
            if (kv.Value != null)
                PCheckBox.SetCheckState(kv.Value, RulesForm.IsInverted(target, kv.Key) ? PCheckBox.STATE_CHECKED : PCheckBox.STATE_UNCHECKED);
    }

    private void Show(GameObject dropdown, List<ChoiceItem> choices, string id)
    {
        if (dropdown == null || choices == null) return;
        var item = RulesForm.FindChoice(choices, id);
        Choice pick = null;
        foreach (var e in Entries(choices)) if (ReferenceEquals(e.Item, item)) { pick = e; break; }
        PComboBox<Choice>.SetSelectedItem(dropdown, pick ?? new Choice(item), false); // "(?)" entries are not in the list
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SetField(GameObject field, string text)
    {
        var input = field.GetComponent<TMP_InputField>();
        if (input != null && input.text != text) input.text = text;
    }

    // ---- helpers -------------------------------------------------------------------------------------------

    private void Guard(string what, System.Action action) // System.Action: the game has a global type named Action
    {
        try { if (target != null) action(); }
        catch (Exception e) { Fail(what, e); }
    }

    private static Color GameUiColor(Rgba c) => new Color(c.R, c.G, c.B, c.A);

    private void EnsureLists()
    {
        if (attrs != null) return;
        // assign only when fully built, so a failure retries cleanly next time
        var all = new List<AttrEntry>();
        var t = new List<KeyValuePair<string, string>>();
        var s = new List<KeyValuePair<string, string>>();
        var db = Db.Get();
        // Ordering and filtering: DoorRulesCore.AttributeCatalog (skill attributes first, hidden ones dropped).
        foreach (var x in db.Attributes.resources)
            all.Add(new AttrEntry(x.Id, Labels.AttributeDisplay(x.Name, x.Id, LookupString), Visibility(x.ShowInUI)));
        // Only Duplicant and Bionic traits (DoorRulesCore.TraitCatalog); internal and critter traits are left out.
        var cands = new List<TraitCandidate>();
        AddTraits(cands, db, TUNING.DUPLICANTSTATS.GOODTRAITS, TraitGroup.Duplicant);
        AddTraits(cands, db, TUNING.DUPLICANTSTATS.BADTRAITS, TraitGroup.Duplicant);
        AddTraits(cands, db, TUNING.DUPLICANTSTATS.NEEDTRAITS, TraitGroup.Duplicant);
        AddTraits(cands, db, TUNING.DUPLICANTSTATS.STRESSTRAITS, TraitGroup.Duplicant);
        AddTraits(cands, db, TUNING.DUPLICANTSTATS.JOYTRAITS, TraitGroup.Duplicant);
        AddTraits(cands, db, TUNING.DUPLICANTSTATS.GENESHUFFLERTRAITS, TraitGroup.Duplicant);
        AddTraits(cands, db, TUNING.DUPLICANTSTATS.SPECIALTRAITS, TraitGroup.Duplicant);
        AddTraits(cands, db, TUNING.DUPLICANTSTATS.BIONICBUGTRAITS, TraitGroup.Bionic);
        AddTraits(cands, db, TUNING.DUPLICANTSTATS.BIONICUPGRADETRAITS, TraitGroup.Bionic);
        t.AddRange(TraitCatalog.Build(cands));
        foreach (var x in db.Skills.resources) s.Add(new KeyValuePair<string, string>(x.Id, Labels.Display(x.Name, x.Id)));
        traits = RulesForm.BuildChoices(t);
        skills = RulesForm.BuildChoices(s);
        attrs = RulesForm.BuildChoices(AttributeCatalog.Build(all));
    }

    // One game list. A list missing after a game update is skipped (logged), the others still load.
    private static void AddTraits(List<TraitCandidate> into, Db db, List<TUNING.DUPLICANTSTATS.TraitVal> list, TraitGroup group)
    {
        try
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                var tv = list[i];
                var trait = string.IsNullOrEmpty(tv.id) ? null : db.traits.TryGet(tv.id);
                bool available = trait != null && DlcManager.IsCorrectDlcSubscribed(tv.requiredDlcIds, tv.forbiddenDlcIds);
                into.Add(new TraitCandidate(tv.id, trait != null ? trait.Name : null, group, available));
            }
        }
        catch (Exception e) { Safe.Log("Traits " + group, e); }
    }

    // The game's own checkmark sprite; PLib's check mark if a game update renamed it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Sprite RetryIcon()
    {
        try { var s = Assets.GetSprite("check"); if (s != null) return s; }
        catch (Exception e) { Safe.Log("ApplyIcon", e); }
        return PUITuning.Images.Checked;
    }

    private static AttrVisibility Visibility(Klei.AI.Attribute.Display d) =>
        d == Klei.AI.Attribute.Display.Skill ? AttrVisibility.Skill
        : d == Klei.AI.Attribute.Display.Never ? AttrVisibility.Hidden
        : AttrVisibility.Visible;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string LookupString(string key) =>
        Strings.TryGet(key, out var e) && e != null ? e.String : null;
}