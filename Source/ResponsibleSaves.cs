using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace BioBatareika;

/// <summary>
/// Responsible mode: immediately after a bad event starts (raids and other threats,
/// diseases) or a colony pawn dies, queue a vanilla autosave. Reloading then always
/// puts the player AFTER the event, so alt-F4 can't undo it.
/// Patching is done through pure reflection (no compile-time HarmonyLib references)
/// so the mod loads fine without the Harmony mod; the feature is then disabled.
/// </summary>
[StaticConstructorOnStartup]
internal static class ResponsibleSaves
{
    private static bool patchAttempted;

    private static int lastQueuedTick = -100000;

    private static BioBatteryModSettings Settings => BioBatteryMod.SettingsInstance;

    static ResponsibleSaves()
    {
        try
        {
            TryPatch();
        }
        catch (Exception e)
        {
            Log.Warning("Bio Batareika: responsible-mode autosaves failed to initialize (" + e.GetType().Name + ": " + e.Message + "). Everything else keeps working.");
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
            Log.Warning("Bio Batareika: мод Harmony не найден — автосейв «ответственного режима» отключён. Всё остальное работает.");
            return;
        }

        Type harmonyType = harmonyAsm.GetType("HarmonyLib.Harmony");
        Type harmonyMethodType = harmonyAsm.GetType("HarmonyLib.HarmonyMethod");
        if (harmonyType == null || harmonyMethodType == null)
        {
            Log.Warning("Bio Batareika: не удалось найти типы Harmony — автосейв «ответственного режима» отключён.");
            return;
        }

        MethodInfo patchMethod = harmonyType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(m => m.Name == "Patch" && m.GetParameters().Length == 6);
        MethodInfo incidentPostfix = typeof(ResponsibleSaves).GetMethod(nameof(IncidentTryExecutePostfix), BindingFlags.Public | BindingFlags.Static);
        MethodInfo killPostfix = typeof(ResponsibleSaves).GetMethod(nameof(PawnKillPostfix), BindingFlags.Public | BindingFlags.Static);
        MethodInfo incidentOriginal = typeof(IncidentWorker).GetMethod("TryExecute", BindingFlags.Public | BindingFlags.Instance);
        MethodInfo killOriginal = typeof(Pawn).GetMethod("Kill", BindingFlags.Public | BindingFlags.Instance, null,
            new Type[] { typeof(DamageInfo?), typeof(Hediff) }, null);
        if (patchMethod == null || incidentPostfix == null || killPostfix == null || incidentOriginal == null || killOriginal == null)
        {
            Log.Warning("Bio Batareika: responsible-mode patch targets not found — feature disabled.");
            return;
        }

        object harmony = Activator.CreateInstance(harmonyType, "baraaoi.biobatareika.responsible");
        object incidentHarmonyMethod = Activator.CreateInstance(harmonyMethodType, incidentPostfix);
        object killHarmonyMethod = Activator.CreateInstance(harmonyMethodType, killPostfix);
        patchMethod.Invoke(harmony, new object[] { incidentOriginal, null, incidentHarmonyMethod, null, null, null });
        patchMethod.Invoke(harmony, new object[] { killOriginal, null, killHarmonyMethod, null, null, null });
        Log.Message("Bio Batareika: автосейв после плохих событий активен (только в мирах, созданных в ответственном/пермадэф-режиме).");
    }

    public static void IncidentTryExecutePostfix(IncidentWorker __instance, IncidentParms parms, bool __result)
    {
        try
        {
            if (!__result || Settings == null || !Settings.responsibleMode)
            {
                return;
            }
            if (!Current.Game.Info.permadeathMode)
            {
                return; // only worlds created in permadeath ("responsible") mode
            }
            IncidentCategoryDef category = __instance.def?.category;
            if (category != IncidentCategoryDefOf.ThreatSmall
                && category != IncidentCategoryDefOf.ThreatBig
                && category != IncidentCategoryDefOf.DiseaseHuman)
            {
                return;
            }
            bool playerAffected = false;
            if (parms.target is Map map)
            {
                playerAffected = map.IsPlayerHome;
            }
            else if (parms.target is Caravan caravan)
            {
                playerAffected = caravan.IsPlayerControlled;
            }
            if (playerAffected)
            {
                TryQueueSave();
            }
        }
        catch (Exception e)
        {
            Log.ErrorOnce("Bio Batareika responsible-mode incident hook error: " + e, 774012);
        }
    }

    public static void PawnKillPostfix(Pawn __instance)
    {
        try
        {
            if (Settings == null || !Settings.responsibleMode)
            {
                return;
            }
            if (!Current.Game.Info.permadeathMode)
            {
                return; // only worlds created in permadeath ("responsible") mode
            }
            Pawn pawn = __instance;
            if (pawn == null || pawn.RaceProps.Humanlike == false)
            {
                return;
            }
            bool colonyMember = pawn.Faction == Faction.OfPlayer || pawn.IsPrisonerOfColony;
            if (colonyMember)
            {
                TryQueueSave();
            }
        }
        catch (Exception e)
        {
            Log.ErrorOnce("Bio Batareika responsible-mode kill hook error: " + e, 774013);
        }
    }

    private static void TryQueueSave()
    {
        if (Current.ProgramState != ProgramState.Playing || Find.Autosaver == null)
        {
            return;
        }
        if (GameDataSaveLoader.SavingIsTemporarilyDisabled)
        {
            return;
        }
        int now = Find.TickManager?.TicksGame ?? 0;
        if (now - lastQueuedTick < 1500)
        {
            return; // one save per burst (e.g., several deaths in the same raid)
        }
        lastQueuedTick = now;
        LongEventHandler.QueueLongEvent(Find.Autosaver.DoAutosave, "Autosaving", doAsynchronously: false, null);
    }
}
