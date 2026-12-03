using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace BioBatareika;

/// <summary>
/// Hides pawns held inside bio-batteries (colonists, slaves — anything alive in a pod)
/// from the top colonist bar. Patching is done through pure reflection so the mod loads
/// and works even when the Harmony mod is absent — hiding is then simply disabled.
/// Never reference HarmonyLib types here: on .NET 472 the JIT resolves every type used
/// in a method before running it, which would crash the game without Harmony installed.
/// </summary>
[StaticConstructorOnStartup]
internal static class ColonistBarHiding
{
    private static bool patchAttempted;

    static ColonistBarHiding()
    {
        try
        {
            TryPatch();
        }
        catch (Exception e)
        {
            Log.Warning("Bio Batareika: hiding pod occupants from the colonist bar failed (" + e.GetType().Name + ": " + e.Message + "). Everything else keeps working.");
        }
    }

    private static void TryPatch()
    {
        if (patchAttempted)
        {
            return;
        }
        patchAttempted = true;

        Assembly harmonyAsm;
        try
        {
            harmonyAsm = Assembly.Load("0Harmony");
        }
        catch
        {
            Log.Warning("Bio Batareika: мод Harmony не найден — пешки в капсулах останутся видимыми в верхней панели колонистов. Всё остальное работает.");
            return;
        }

        Type harmonyType = harmonyAsm.GetType("HarmonyLib.Harmony");
        Type harmonyMethodType = harmonyAsm.GetType("HarmonyLib.HarmonyMethod");
        if (harmonyType == null || harmonyMethodType == null)
        {
            Log.Warning("Bio Batareika: не удалось найти типы Harmony — скрытие из панели отключено. Всё остальное работает.");
            return;
        }

        MethodInfo postfix = typeof(ColonistBarHiding)
            .GetMethod(nameof(CheckRecacheEntriesPostfix), BindingFlags.Public | BindingFlags.Static);
        MethodInfo original = typeof(ColonistBar)
            .GetMethod("CheckRecacheEntries", BindingFlags.NonPublic | BindingFlags.Instance);
        if (postfix == null || original == null)
        {
            Log.Warning("Bio Batareika: ColonistBar.CheckRecacheEntries not found — hiding disabled.");
            return;
        }

        object harmony = Activator.CreateInstance(harmonyType, "baraaoi.biobatareika");
        object harmonyMethod = Activator.CreateInstance(harmonyMethodType, postfix);
        MethodInfo patchMethod = harmonyType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(m => m.Name == "Patch" && m.GetParameters().Length == 6);
        if (patchMethod == null)
        {
            Log.Warning("Bio Batareika: Harmony.Patch not found — hiding disabled.");
            return;
        }
        patchMethod.Invoke(harmony, new object[] { original, null, harmonyMethod, null, null, null });
        Log.Message("Bio Batareika: пешки в биобатарейках скрываются из верхней панели колонистов.");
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

    private static bool ResolveTargets(out FieldInfo cachedDrawLocs, out FieldInfo cachedScale, out FieldInfo drawLocsFinder,
        out FieldInfo cachedReorderableGroups, out MethodInfo calculateDrawLocs)
    {
        cachedDrawLocs = typeof(ColonistBar).GetField("cachedDrawLocs", BindingFlags.NonPublic | BindingFlags.Instance);
        cachedScale = typeof(ColonistBar).GetField("cachedScale", BindingFlags.NonPublic | BindingFlags.Instance);
        drawLocsFinder = typeof(ColonistBar).GetField("drawLocsFinder", BindingFlags.NonPublic | BindingFlags.Instance);
        cachedReorderableGroups = typeof(ColonistBar).GetField("cachedReorderableGroups", BindingFlags.NonPublic | BindingFlags.Instance);
        calculateDrawLocs = typeof(ColonistBarDrawLocsFinder)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(m => m.Name == "CalculateDrawLocs" && m.GetParameters().Length == 3);
        return cachedDrawLocs != null && cachedScale != null && drawLocsFinder != null
            && cachedReorderableGroups != null && calculateDrawLocs != null;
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

        if (!ResolveTargets(out FieldInfo cachedDrawLocsField, out FieldInfo cachedScaleField,
            out FieldInfo drawLocsFinderField, out FieldInfo cachedReorderableGroupsField,
            out MethodInfo calculateDrawLocsMethod))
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

        List<int> reorderable = (List<int>)cachedReorderableGroupsField.GetValue(bar);
        reorderable.Clear();
        foreach (ColonistBar.Entry e in kept)
        {
            reorderable.Add(-1);
        }

        int groupsCount = kept.Count > 0 ? kept.Max(e => e.group) + 1 : 0;
        ColonistBarDrawLocsFinder finder = (ColonistBarDrawLocsFinder)drawLocsFinderField.GetValue(bar);
        List<Vector2> drawLocs = (List<Vector2>)cachedDrawLocsField.GetValue(bar);
        object[] args = { drawLocs, null, groupsCount };
        calculateDrawLocsMethod.Invoke(finder, args);
        cachedScaleField.SetValue(bar, (float)args[1]);

        bar.drawer.Notify_RecachedEntries();
    }
}
