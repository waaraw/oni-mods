using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using PeterHan.PLib.Options;

/// <summary>
/// Mods screen > Movable Windows > Options (PLib POptions, registered in ModEntry.OnLoad). Saved by PLib as JSON in
/// the shared mod config folder. New options may be appended; never rename a property (the file refers to the names).
/// The window layouts themselves are not options: they live in their own per-PC file (WindowLayouts).
/// </summary>
[JsonObject(MemberSerialization.OptIn)]
[ConfigFile(SharedConfigLocation: true)]
[ModInfo(MovableWindowsOptions.GitHub)] // link shown in the Options dialog
public sealed class MovableWindowsOptions : IOptions
{
    public const string Author = "Cormac The Hevonen";
    public const string GitHub = "https://github.com/waaraw";

    [Option("Outline while Alt is held", "Hold Alt to see an outline around the window that Alt + right-drag will scale.")]
    [JsonProperty]
    public bool ShowOutline { get; set; } = true;

    private const string Heights = "Window heights";
    private const string HeightTip = " Height on screen in pixels (300 to 2000), used every time the window opens. Leave the box empty for the game's own height, or the height you gave it with Alt + left-drag. While set, Alt + left-drag does not change it.";

    [Option("Vitals", "Vitals window." + HeightTip, Heights, Format = "F0")]
    [Limit(300, 2000)]
    [JsonProperty]
    public int? VitalsHeight { get; set; }

    [Option("Consumables", "Consumables window." + HeightTip, Heights, Format = "F0")]
    [Limit(300, 2000)]
    [JsonProperty]
    public int? ConsumablesHeight { get; set; }

    [Option("Priorities", "Priorities window." + HeightTip, Heights, Format = "F0")]
    [Limit(300, 2000)]
    [JsonProperty]
    public int? PrioritiesHeight { get; set; }

    [Option("Schedule", "Schedule window." + HeightTip, Heights, Format = "F0")]
    [Limit(300, 2000)]
    [JsonProperty]
    public int? ScheduleHeight { get; set; }

    [Option("Attributes", "Attributes window (from the Attribute Info Screen mod; set each time it opens, its own resize still works)." + HeightTip, Heights, Format = "F0")]
    [Limit(300, 2000)]
    [JsonProperty]
    public int? AttributesHeight { get; set; }

    private const string Scales = "Window scales";
    private const string ScaleTip = " Size in percent (40 to 100; less counts as 40), like the game's own Interface Scale (Options > Graphics), which it replaces for this window. 0 = follow the game's setting (and Alt + right-drag). While set, Alt + right-drag does not change it.";

    [Option("Vitals", "Vitals window." + ScaleTip, Scales)]
    [Limit(0, 100)]
    [JsonProperty]
    public int VitalsScale { get; set; } = 100;

    [Option("Consumables", "Consumables window." + ScaleTip, Scales)]
    [Limit(0, 100)]
    [JsonProperty]
    public int ConsumablesScale { get; set; } = 100;

    [Option("Priorities", "Priorities window." + ScaleTip, Scales)]
    [Limit(0, 100)]
    [JsonProperty]
    public int PrioritiesScale { get; set; } = 100;

    [Option("Schedule", "Schedule window." + ScaleTip, Scales)]
    [Limit(0, 100)]
    [JsonProperty]
    public int ScheduleScale { get; set; } = 100;

    [Option("Attributes", "Attributes window (from the Attribute Info Screen mod)." + ScaleTip, Scales)]
    [Limit(0, 100)]
    [JsonProperty]
    public int AttributesScale { get; set; } = 100;

    [Option("Reset all windows", "Puts every window back where the game places it, at its normal size. Takes effect at once.")]
    public Action<object> ResetAll => _ => WindowLayouts.ResetAll();

    public IEnumerable<IOptionsEntry> CreateOptions() => null;

    public void OnOptionsChanged() => MovableWindowsConfig.Load();
}

/// <summary>The current options, read once per game load and after the Options dialog saves. Any failure means defaults.</summary>
public static class MovableWindowsConfig
{
    public static bool ShowOutline { get; private set; } = true;
    public const string Attributes = "UnityAttributeInfoScreen"; // the Attribute Info Screen mod's window
    private static readonly int[] heights = new int[5], scales = new int[5];

    private static int Index(string screenTypeName)
    {
        switch (screenTypeName)
        {
            case "VitalsTableScreen": return 0;
            case "ConsumablesTableScreen": return 1;
            case "JobsTableScreen": return 2;
            case "ScheduleScreen": return 3;
            case Attributes: return 4;
            default: return -1;
        }
    }

    /// <summary>The height in screen pixels set in Options for a window; 0 = none.</summary>
    public static int HeightFor(string screenTypeName) { int i = Index(screenTypeName); return i < 0 ? 0 : heights[i]; }

    /// <summary>The scale in percent set in Options for a window; 0 = none (the game's own UI scale).</summary>
    public static int ScaleFor(string screenTypeName) { int i = Index(screenTypeName); return i < 0 ? 0 : scales[i]; }

    public static void Load()
    {
        try
        {
            var o = Read();
            ShowOutline = o == null || o.ShowOutline;
            heights[0] = o == null ? 0 : Height(o.VitalsHeight);
            heights[1] = o == null ? 0 : Height(o.ConsumablesHeight);
            heights[2] = o == null ? 0 : Height(o.PrioritiesHeight);
            heights[3] = o == null ? 0 : Height(o.ScheduleHeight);
            heights[4] = o == null ? 0 : Height(o.AttributesHeight);
            scales[0] = o == null ? 100 : Clamp(o.VitalsScale, 100);
            scales[1] = o == null ? 100 : Clamp(o.ConsumablesScale, 100);
            scales[2] = o == null ? 100 : Clamp(o.PrioritiesScale, 100);
            scales[3] = o == null ? 100 : Clamp(o.ScheduleScale, 100);
            scales[4] = o == null ? 100 : Clamp(o.AttributesScale, 100);
            Safe.Info("options: outline " + ShowOutline + ", heights " + string.Join("/", heights) + ", scales " + string.Join("/", scales)
                + (o == null ? " (defaults, no config file yet)" : ""));
        }
        catch (Exception e)
        {
            ShowOutline = true;
            Array.Clear(heights, 0, heights.Length);
            Array.Clear(scales, 0, scales.Length);
            Safe.Log("Options.Load (using defaults)", e);
        }
    }

    private static int Clamp(int v, int max) => v < 0 ? 0 : v > max ? max : v;

    /// <summary>An Options height: empty or 0 = none, else 300 to 2000 pixels.</summary>
    private static int Height(int? v) => v == null || v.Value <= 0 ? 0 : v.Value < 300 ? 300 : v.Value > 2000 ? 2000 : v.Value;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static MovableWindowsOptions Read() => POptions.ReadSettings<MovableWindowsOptions>();

    /// <summary>Folder of the PLib config file: mods/config/MovableWindows/.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string ConfigFolder() => System.IO.Path.GetDirectoryName(POptions.GetConfigFilePath(typeof(MovableWindowsOptions)));
}
