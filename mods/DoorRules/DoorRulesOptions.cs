using System;
using System.Runtime.CompilerServices;
using DoorRulesCore;
using Newtonsoft.Json;
using PeterHan.PLib.Options;

/// <summary>
/// Mods screen > Door Rules > Options (PLib POptions, registered in ModEntry.OnLoad). Chooses which rule types the
/// Door Rules window offers. Saved by PLib as JSON in the shared mod config folder, so it survives mod updates.
/// New options may be appended; never rename a property (the config file refers to the names).
/// </summary>
[JsonObject(MemberSerialization.OptIn)]
[ConfigFile(SharedConfigLocation: true)]
[ModInfo(DoorRulesOptions.GitHub)] // link shown in the Options dialog

public sealed class DoorRulesOptions
{
    public const string Author = "Cormac The Hevonen";
    public const string GitHub = "https://github.com/waaraw";

    [Option("Attribute rule", "Offer the minimum attribute rule (e.g. Excavation at least 20) in the Door Rules window.")]
    [JsonProperty]
    public bool AttributeRule { get; set; } = true;

    [Option("Trait rules", "Offer the required trait and forbidden trait rules.")]
    [JsonProperty]
    public bool TraitRules { get; set; } = true;

    [Option("Skill rule", "Offer the required skill rule.")]
    [JsonProperty]
    public bool SkillRule { get; set; } = true;
}

/// <summary>The current options, read once per game load. Any failure means "everything on".</summary>
public static class DoorRulesConfig
{
    public static RuleCategories Categories { get; private set; } = RuleCategories.All;

    public static void Load()
    {
        try
        {
            var o = Read();
            Categories = o == null ? RuleCategories.All : new RuleCategories(o.AttributeRule, o.TraitRules, o.SkillRule);
            Safe.Info("options: attribute " + Categories.Attribute + ", traits " + Categories.Traits + ", skill " + Categories.Skill
                      + (o == null ? " (defaults, no config file yet)" : ""));
        }
        catch (Exception e)
        {
            Categories = RuleCategories.All;
            Safe.Log("Options.Load (using defaults)", e);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static DoorRulesOptions Read() => POptions.ReadSettings<DoorRulesOptions>();
}
