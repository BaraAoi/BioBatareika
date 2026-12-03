using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace BioBatareika;

/// <summary>
/// Soft Harmony bootstrap: if the Harmony mod is installed, pawns inside bio-batteries
/// (colonists, slaves — anything alive in the pod) are hidden from the top colonist bar.
/// Without Harmony the mod still works, just without the hiding.
/// </summary>
[StaticConstructorOnStartup]
internal static class ColonistBarHiding
{
    private static readonly FieldInfo CachedDrawLocsField = AccessTools.Field(typeof(ColonistBar), "cachedDrawLocs");
    private static readonly FieldInfo CachedScaleField = AccessTools.Field(typeof(ColonistBar), "cachedScale");
    private static readonly FieldInfo DrawLocsFinderField = AccessTools.Field(typeof(ColonistBar), "drawLocsFinder");
    private static readonly FieldInfo CachedReorderableGroupsField = AccessTools.Field(typeof(ColonistBar), "cachedReorderableGroups");
    private static readonly MethodInfo CalculateDrawLocsMethod = AccessTools.Method(typeof(ColonistBarDrawLocsFinder), "CalculateDrawLocs");

    static ColonistBarHiding()
    {
        // Pure-reflection guard: this type must not reference Harmony types unless they exist.
        if (Type.GetType("HarmonyLib.Harmony, 0Harmony", throwOnError: false) == null
            && Type.GetType("HarmonyLib.Harmony, Harmony", throwOnError: false) == null)
        {
            Log.Warning("Bio Batareika: Harmony not found (mod 'Harmony' by Brrainz). Pawns inside bio-batteries will still be shown in the colonist bar. Everything else works fine.");
            return;
        }
        try
        {
            Apply();
            Log.Message("Bio Batareika: colonist bar hiding active (pawns inside pods are hidden).");
        }
        catch (Exception e)
        {
            Log.Error("Bio Batareika: failed to patch the colonist bar: " + e);
        }
    }

    private static void Apply()
    {
        Harmony harmony = new Harmony("baraaoi.biobatareika");
        harmony.Patch(
            AccessTools.Method(typeof(ColonistBar), "CheckRecacheEntries"),
            postfix: new HarmonyMethod(typeof(ColonistBarHiding), nameof(CheckRecacheEntriesPostfix)));
    }

    public static void CheckRecacheEntriesPostfix(ColonistBar __instance)
    {
        try
        {
            FilterEntries(__instance);
        }
        catch (Exception e)
        {
            Log.ErrorOnce("Bio Batareika colonist bar filter error: " + e, 774011);
        }
    }

    private static void FilterEntries(ColonistBar bar)
    {
        List<ColonistBar.Entry> entries = bar.Entries;
        if (entries.Count == 0)
        {
            return;
        }

        bool any = false;
        foreach (ColonistBar.Entry e in entries)
        {
            if (e.pawn != null && e.pawn.ParentHolder is Building_BioBattery)
            {
                any = true;
                break;
            }
        }
        if (!any)
        {
            return;
        }

        Dictionary<int, Map> groupMaps = new Dictionary<int, Map>();
        List<ColonistBar.Entry> kept = new List<ColonistBar.Entry>(entries.Count);
        HashSet<int> aliveGroups = new HashSet<int>();
        foreach (ColonistBar.Entry e in entries)
        {
            if (e.map != null && !groupMaps.ContainsKey(e.group))
            {
                groupMaps.Add(e.group, e.map);
            }
            if (e.pawn != null && e.pawn.ParentHolder is Building_BioBattery)
            {
                continue;
            }
            kept.Add(e);
            aliveGroups.Add(e.group);
        }

        // Vanilla adds a placeholder entry for maps with no colonists — keep the same
        // behavior so group frames/rows do not break when a map's colonists are all in pods.
        foreach (KeyValuePair<int, Map> kv in groupMaps)
        {
            if (!aliveGroups.Contains(kv.Key))
            {
                kept.Add(new ColonistBar.Entry(null, kv.Value, kv.Key));
            }
        }
        kept = kept.OrderBy(e => e.group).ToList();

        entries.Clear();
        foreach (ColonistBar.Entry e in kept)
        {
            entries.Add(e);
        }

        List<int> reorderable = (List<int>)CachedReorderableGroupsField.GetValue(bar);
        reorderable.Clear();
        foreach (ColonistBar.Entry e in kept)
        {
            reorderable.Add(-1);
        }

        int groupsCount = kept.Count > 0 ? kept.Max(e => e.group) + 1 : 0;
        ColonistBarDrawLocsFinder finder = (ColonistBarDrawLocsFinder)DrawLocsFinderField.GetValue(bar);
        List<Vector2> drawLocs = (List<Vector2>)CachedDrawLocsField.GetValue(bar);
        object[] args = { drawLocs, null, groupsCount };
        CalculateDrawLocsMethod.Invoke(finder, args);
        CachedScaleField.SetValue(bar, (float)args[1]);

        bar.drawer.Notify_RecachedEntries();
    }
}
