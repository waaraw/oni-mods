using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using DoorRulesCore;
using Klei.AI;
using UnityEngine;

/// <summary>
/// One scheduler for all doors: single Update, time-sliced (0.5 ms/frame budget), staggered doors,
/// cached permanent attribute values per Duplicant, no per-evaluation allocations.
/// Nothing thrown here can reach the game: every door and the whole loop are guarded.
/// </summary>
public class DoorRulesManager : MonoBehaviour
{
    private const float EvalInterval = 1f;
    private const float CacheTtl = 2f;
    private const double BudgetMs = 0.5;
    private const float PruneInterval = 60f;
    private const int MaxManagerErrors = 10;

    private static readonly List<DoorRules> doors = new List<DoorRules>();
    private static readonly Dictionary<int, Cache> caches = new Dictionary<int, Cache>();
    private static readonly List<AttributeModifier> tempBuffer = new List<AttributeModifier>();
    private static readonly List<int> pruneBuffer = new List<int>();

    private readonly Stopwatch watch = new Stopwatch();
    private int cursor;
    private float nextPrune;
    private int managerErrors;

    private class Cache
    {
        public float Stamp;
        public readonly Dictionary<string, float> Attrs = new Dictionary<string, float>();
    }

    public static void Register(DoorRules d)
    {
        if (doors.Contains(d)) return;
        d.NextEval = Time.unscaledTime + UnityEngine.Random.value * EvalInterval; // stagger
        doors.Add(d);
    }

    public static void Unregister(DoorRules d) { doors.Remove(d); }

    private void Update()
    {
        if (managerErrors >= MaxManagerErrors) return; // switched itself off after repeated failures
        try
        {
            if (doors.Count == 0) return;
            float now = Time.unscaledTime;
            watch.Reset();
            watch.Start();

            int remaining = doors.Count;
            while (remaining-- > 0 && doors.Count > 0)
            {
                if (cursor >= doors.Count) cursor = 0;
                var d = doors[cursor];
                if (d == null) { doors.RemoveAt(cursor); continue; }
                cursor++;

                if (d.Faulted || now < d.NextEval || !d.NeedsEvaluation) continue; // cheap checks first
                d.NextEval = now + EvalInterval;
                try { d.Evaluate(); }
                catch (Exception e) { Safe.Log("Manager.Evaluate", e); } // Evaluate guards itself; belt and braces

                if (watch.Elapsed.TotalMilliseconds > BudgetMs) break;
            }

            if (now > nextPrune)
            {
                nextPrune = now + PruneInterval;
                Prune(now);
            }
        }
        catch (Exception e)
        {
            managerErrors++;
            Safe.Log("Manager.Update", e);
        }
    }

    private static void Prune(float now)
    {
        pruneBuffer.Clear();
        foreach (var kv in caches)
            if (now - kv.Value.Stamp > PruneInterval) pruneBuffer.Add(kv.Key);
        for (int i = 0; i < pruneBuffer.Count; i++) caches.Remove(pruneBuffer[i]);
    }

    /// <summary>
    /// Permanent attribute value (cached). Missing attribute: -infinity.
    /// NaN means "could not be computed": callers must then leave the Duplicant unchanged.
    /// </summary>
    public static float GetAttribute(MinionIdentity m, string id)
    {
        try
        {
            int key = m.GetInstanceID();
            float now = Time.unscaledTime;
            if (!caches.TryGetValue(key, out var c)) { c = new Cache(); caches[key] = c; }
            if (now - c.Stamp > CacheTtl) { c.Attrs.Clear(); c.Stamp = now; }
            if (!c.Attrs.TryGetValue(id, out var v))
            {
                v = ComputeWithFallback(m, id);
                c.Attrs[id] = v;
            }
            return v;
        }
        catch (Exception e)
        {
            Safe.Log("GetAttribute", e);
            return float.NaN;
        }
    }

    private static float ComputeWithFallback(MinionIdentity m, string id)
    {
        try { return ComputePermanent(m, id); }
        catch (Exception e)
        {
            Safe.Log("ComputePermanent failed, falling back to base value", e);
            try { return ComputeBase(m, id); }
            catch (Exception e2)
            {
                Safe.Log("ComputeBase failed", e2);
                return float.NaN;
            }
        }
    }

    // Base value plus permanent modifiers only: active effects and worn equipment are left out (CollectTemporary).
    // Same formula as AttributeInstance.GetTotalValue (DoorRulesCore.AttributeAccumulator, unit-tested).
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float ComputePermanent(MinionIdentity m, string id)
    {
        var attr = m.GetAttributes()?.Get(id);
        if (attr == null) return float.NegativeInfinity;

        CollectTemporary(m);

        var acc = new AttributeAccumulator(attr.GetBaseValue());
        var mods = attr.Modifiers; // ArrayRef<T>: indexable struct, no enumerator
        for (int i = 0; i < mods.Count; i++)
        {
            var mod = mods[i];
            if (mod == null || mod.UIOnly || IsTemporary(mod)) continue;
            acc.Add(mod.Value, mod.IsMultiplier);
        }
        var def = attr.Attribute;
        return def == null ? acc.Total() : acc.Total(def.TotalValueLowerBound, def.TotalValueUpperBound);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float ComputeBase(MinionIdentity m, string id)
    {
        var attr = m.GetAttributes()?.Get(id);
        return attr == null ? float.NegativeInfinity : attr.GetBaseValue();
    }

    // Non-permanent modifiers, left out of the rule's value:
    //  - every active effect, timed or not (morale, food, rooms, status effects);
    //  - worn equipment (Atmo Suit etc.): Equipment.Equip adds def.AttributeModifiers to the Duplicant and
    //    Unequip removes them (api/Equipment.cs).
    // Kept: base value, traits, skills/perks, attribute experience.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CollectTemporary(MinionIdentity m)
    {
        tempBuffer.Clear();
        try { CollectEffects(m); }
        catch (Exception e) { Safe.Log("CollectEffects", e); throw; } // fall back to base value, never over-count
        try { CollectEquipment(m); }
        catch (Exception e) { Safe.Log("CollectEquipment", e); throw; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CollectEffects(MinionIdentity m)
    {
        var fx = m.GetComponent<Effects>();
        if (fx == null) return;
        // Effects.effects is private; this public list has the id of every active effect (timed and untimed).
        var all = fx.GetAllEffectsForSerialization();
        if (all == null) return;
        for (int i = 0; i < all.Count; i++)
        {
            var inst = fx.Get(all[i].id);
            if (inst?.effect?.SelfModifiers != null) tempBuffer.AddRange(inst.effect.SelfModifiers);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CollectEquipment(MinionIdentity m)
    {
        if (m.assignableProxy == null || m.assignableProxy.Get() == null) return;
        var eq = m.GetEquipment();
        if (eq == null) return;
        var slots = eq.Slots;
        for (int i = 0; i < slots.Count; i++)
        {
            var item = slots[i]?.assignable as Equippable;
            var mods = item != null && item.def != null ? item.def.AttributeModifiers : null;
            if (mods != null) tempBuffer.AddRange(mods);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsTemporary(AttributeModifier mod)
    {
        for (int i = 0; i < tempBuffer.Count; i++)
        {
            var t = tempBuffer[i];
            if (t == null) continue;
            if (ReferenceEquals(t, mod) ||
                ModifierMatch.Same(t.AttributeId, t.Value, t.IsMultiplier, t.Description,
                                   mod.AttributeId, mod.Value, mod.IsMultiplier, mod.Description))
                return true;
        }
        return false;
    }
}
