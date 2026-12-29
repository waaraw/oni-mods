using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DoorRulesCore;
using Klei.AI;
using KSerialization;
using UnityEngine;

/// <summary>
/// Per-door rule data and evaluation. No Update loop: DoorRulesManager schedules it.
/// The decision itself is DoorRulesCore.AccessRules (unit-tested); this class only reads game state
/// and writes permissions.
/// Safety rules: no exception leaves this class; a Duplicant that cannot be evaluated is
/// left unchanged (never locked out by an error); a door that keeps failing is paused.
/// Methods that touch game APIs are NoInlining so a missing member (after a game update)
/// is thrown inside a try block instead of while compiling a caller.
/// </summary>
[SerializationConfig(MemberSerialization.OptIn)]
public class DoorRules : KMonoBehaviour, IRuleSettings
{
#pragma warning disable CS0649 // assigned by the game's [MyCmpGet] injection
    [MyCmpGet] private AccessControl access;
#pragma warning restore CS0649

    // Save fields: only append, never rename or remove.
    // Unused (save compatibility).
    [Serialize] public bool Enabled;
    [Serialize] public string MinAttribute = "";
    [Serialize] public float MinValue;
    [Serialize] public string RequiredTrait = "";
    [Serialize] public string ForbiddenTrait = "";
    [Serialize] public string RequiredSkill = "";
    // Unused (save compatibility).
    [Serialize] public string OverrideData = "";
    // Unused (save compatibility).
    [Serialize] public bool ManualWins;
    // Permissions this mod wrote, "id:permission+1;..." (WrittenCodec), to tell them apart from manual ones.
    [Serialize] public string ModWritten = "";
    // Set after migrating Enabled: rules of a door that had it off are cleared (they had no effect).
    [Serialize] public bool CheckboxMigrated;
    // Checkbox "Rules override door default": failing Duplicants are blocked even if the default lets them pass.
    [Serialize] public bool OverrideDefault;
    // "Invert" checkbox of each rule, DoorRulesCore.RuleInvert bits (0 = none, also for saves made before it existed).
    [Serialize] public int InvertRules;

    public const int FollowRules = OverrideMode.FollowRules, AlwaysAllow = OverrideMode.AlwaysAllow, AlwaysBlock = OverrideMode.AlwaysBlock;

    [NonSerialized] public float NextEval;
    [NonSerialized] private readonly FaultTracker faults = new FaultTracker();

    public bool Faulted => faults.Faulted;

    /// <summary>Manager filter: rules to apply, or permissions of ours still to give back.</summary>
    public bool NeedsEvaluation => !string.IsNullOrEmpty(ModWritten) || RulesForm.IsActive(this, DoorRulesConfig.Categories);

    // IRuleSettings (the Door Rules window edits through DoorRulesCore.RulesForm). Fields stay fields: the save format
    // is unchanged.
    string IRuleSettings.MinAttribute { get => MinAttribute; set => MinAttribute = value ?? ""; }
    float IRuleSettings.MinValue { get => MinValue; set => MinValue = value; }
    string IRuleSettings.RequiredTrait { get => RequiredTrait; set => RequiredTrait = value ?? ""; }
    string IRuleSettings.ForbiddenTrait { get => ForbiddenTrait; set => ForbiddenTrait = value ?? ""; }
    string IRuleSettings.RequiredSkill { get => RequiredSkill; set => RequiredSkill = value ?? ""; }
    bool IRuleSettings.OverrideDefault { get => OverrideDefault; set => OverrideDefault = value; }
    RuleInvert IRuleSettings.Invert { get => (RuleInvert)InvertRules & RuleInvert.All; set => InvertRules = (int)(value & RuleInvert.All); }
    public void MarkChanged() { NextEval = 0f; ChangeStamp++; }

    /// <summary>Bumped on every change; the window compares it to refresh a door changed elsewhere (Copy Settings).</summary>
    [NonSerialized] public int ChangeStamp;

    protected override void OnPrefabInit()
    {
        base.OnPrefabInit();
        // Same event the game's own AccessControl uses for the Copy Settings tool (GameHashes.CopySettings).
        try { Subscribe((int)GameHashes.CopySettings, OnCopySettings); }
        catch (Exception e) { Safe.Log("DoorRules.OnPrefabInit", e); }
    }

    private void OnCopySettings(object data)
    {
        try
        {
            var src = (data as GameObject) != null ? ((GameObject)data).GetComponent<DoorRules>() : null;
            if (src == null || src == this) return;
            RulesForm.CopyRules(this, src);
            // AccessControl copies every per-Duplicant permission of the source door; copy our record of which of
            // them the mod wrote, so they stay the mod's (updated by the rules) and the player's stay the player's.
            ModWritten = src.ModWritten ?? "";
            CheckboxMigrated = true;
            faults.Reset();
            MarkChanged();
        }
        catch (Exception e) { Safe.Log("DoorRules.OnCopySettings", e); }
    }

    protected override void OnSpawn()
    {
        base.OnSpawn();
        try
        {
            MigrateCheckbox();
            DoorRulesManager.Register(this);
        }
        catch (Exception e) { Safe.Log("DoorRules.OnSpawn", e); }
    }

    protected override void OnCleanUp()
    {
        try { DoorRulesManager.Unregister(this); }
        catch (Exception e) { Safe.Log("DoorRules.OnCleanUp", e); }
        base.OnCleanUp();
    }

    private void MigrateCheckbox()
    {
        if (CheckboxMigrated) return;
        CheckboxMigrated = true;
        if (Enabled) return;          // rules were on: keep them
        bool had = MinAttribute.Length > 0 || RequiredTrait.Length > 0 || ForbiddenTrait.Length > 0 || RequiredSkill.Length > 0;
        MinAttribute = ""; MinValue = 0f; RequiredTrait = ""; ForbiddenTrait = ""; RequiredSkill = "";
        if (had) Safe.Info("cleared the rules of a door whose old 'Enable' checkbox was off (they had no effect)");
    }

    /// <summary>Clears the paused state and evaluates once (used by the window's Retry button).</summary>
    public void Retry()
    {
        faults.Reset();
        Evaluate();
    }

    public void Evaluate()
    {
        if (faults.Faulted) return;
        int errors = 0;
        try
        {
            if (access == null) return;
            // Rule types switched off in the Mods screen Options are not applied (values stay saved).
            var rules = RulesForm.Rules(this, DoorRulesConfig.Categories);
            if (!rules.HasAnyRule) { ReleaseAll(); return; } // no rules: give back what the mod set, then idle
            var list = Components.LiveMinionIdentities.Items;
            for (int i = 0; i < list.Count; i++)
            {
                try
                {
                    var m = list[i];
                    if (m == null) continue;
                    // Per-Duplicant choices live in the game's own Access Control (SetAccess obeys them);
                    // the old panel overrides (OverrideData) are no longer used.
                    GameDupeFacts.Instance.Current = m;
                    var decision = AccessRules.Decide(rules, FollowRules, GameDupeFacts.Instance);
                    if (decision == Decision.Unknown) continue; // leave this Duplicant unchanged
                    SetAccess(m, decision == Decision.Allow);
                }
                catch (Exception e)
                {
                    Safe.Log("DoorRules.Evaluate", e);
                    if (++errors >= 3) break;       // don't repeat the same failure for everyone
                }
                finally { GameDupeFacts.Instance.Current = null; }
            }
        }
        catch (Exception e)
        {
            Safe.Log("DoorRules.Evaluate(outer)", e);
            errors++;
        }

        if (faults.RecordPass(errors))
            Safe.Log("DoorRules", new Exception("A door was paused after repeated errors.")); // panel offers a retry
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool TryGetKey(MinionIdentity m, out int key)
    {
        key = 0;
        var kp = m.GetComponent<KPrefabID>();
        if (kp == null) return false;
        key = kp.InstanceID;
        return true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SetAccess(MinionIdentity m, bool allow)
    {
        if (m.assignableProxy == null) return;
        var proxy = m.assignableProxy.Get();
        if (proxy == null || !TryGetKey(m, out int key)) return;
        var current = access.GetSetPermission(proxy);

        var written = WrittenCodec.Get(WrittenMap(), key);
        bool isDefault = access.IsDefaultPermission(proxy);
        switch (ManualPriority.Plan(allow, OverrideDefault, isDefault, written, (int)current))
        {
            case AccessAction.Allow:
                // Write only on change (SetPermission can trigger pathing updates). A Duplicant on default gets an
                // explicit entry so a later change of the door's default does not lock them out.
                if (isDefault || current != AccessControl.Permission.Both)
                    access.SetPermission(proxy, AccessControl.Permission.Both);
                Remember(key, (int)AccessControl.Permission.Both);
                break;
            case AccessAction.Block:
                // Write only on change (SetPermission can trigger pathing updates). A Duplicant on default gets an
                // explicit entry so a later change of the door's default does not let them through.
                if (isDefault || current != AccessControl.Permission.Neither)
                    access.SetPermission(proxy, AccessControl.Permission.Neither);
                Remember(key, (int)AccessControl.Permission.Neither);
                break;
            case AccessAction.Release:
                access.ClearPermission(proxy); // follows the door's default again
                Remember(key, WrittenCodec.None);
                break;
            default:
                if (written != WrittenCodec.None) Remember(key, WrittenCodec.None);
                break;
        }
    }

    /// <summary>
    /// The door has no rules (all None, or rule types switched off in Options): every Duplicant the mod changed and
    /// the player did not touch since goes back to Default Access. Then the mod forgets this door.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReleaseAll()
    {
        if (string.IsNullOrEmpty(ModWritten)) return;
        var map = WrittenMap();
        var list = Components.LiveMinionIdentities.Items;
        int released = 0;
        for (int i = 0; i < list.Count; i++)
        {
            try
            {
                var m = list[i];
                if (m == null || m.assignableProxy == null || !TryGetKey(m, out int key)) continue;
                int w = WrittenCodec.Get(map, key);
                if (w == WrittenCodec.None) continue;
                var proxy = m.assignableProxy.Get();
                if (proxy == null) continue;
                if (ManualPriority.ModMayRelease(access.IsDefaultPermission(proxy), w, (int)access.GetSetPermission(proxy)))
                {
                    access.ClearPermission(proxy); // back to Default Access
                    released++;
                }
            }
            catch (Exception e) { Safe.Log("DoorRules.ReleaseAll", e); }
        }
        ModWritten = "";                  // forget everything, including Duplicants no longer alive
        if (released > 0) Safe.Info("rules removed from a door: " + released + " Duplicant(s) back to default access");
    }

    [NonSerialized] private Dictionary<int, int> written;
    [NonSerialized] private string writtenFrom;

    private Dictionary<int, int> WrittenMap()
    {
        if (written == null || !ReferenceEquals(writtenFrom, ModWritten))
        {
            written = WrittenCodec.Parse(ModWritten);
            writtenFrom = ModWritten;
        }
        return written;
    }

    private void Remember(int key, int permission)
    {
        if (WrittenCodec.Get(WrittenMap(), key) == permission) return; // unchanged: no string rebuild
        ModWritten = WrittenCodec.With(ModWritten, key, permission);
    }

    /// <summary>Reads one Duplicant's facts for AccessRules. One shared instance: no per-evaluation allocation.</summary>
    private sealed class GameDupeFacts : IDupeFacts
    {
        public static readonly GameDupeFacts Instance = new GameDupeFacts();
        public MinionIdentity Current;

        public float Attribute(string id) => DoorRulesManager.GetAttribute(Current, id);

        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool? HasTrait(string id)
        {
            var traits = Current.GetComponent<Traits>();
            return traits == null ? (bool?)null : traits.HasTrait(id);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public bool? HasMasteredSkill(string id)
        {
            var resume = Current.GetComponent<MinionResume>();
            return resume == null ? (bool?)null : resume.HasMasteredSkill(id);
        }
    }
}
