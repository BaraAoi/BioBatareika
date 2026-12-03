using RimWorld;
using UnityEngine;
using Verse;

namespace BioBatareika;

public class HediffCompProperties_BioBatteryCare : HediffCompProperties
{
    public float careDurationHours = 24f;

    public HediffCompProperties_BioBatteryCare()
    {
        compClass = typeof(HediffComp_BioBatteryCare);
    }
}

/// <summary>
/// Tracks whether the pawn is currently under active medical care.
/// Vanilla doctors re-tending the hediff call CompTended (guaranteed path:
/// TendUtility -> HediffWithComps.Tended -> comps), which refreshes careTicksLeft.
/// Independent from HediffComp_TendDuration so recovery does not depend on
/// vanilla tend-timer internals.
/// </summary>
public class HediffComp_BioBatteryCare : HediffComp
{
    public int careTicksLeft;

    public HediffCompProperties_BioBatteryCare CareProps => (HediffCompProperties_BioBatteryCare)props;

    public bool IsCaredFor => careTicksLeft > 0;

    public override void CompPostTickInterval(ref float severityAdjustment, int delta)
    {
        base.CompPostTickInterval(ref severityAdjustment, delta);
        if (careTicksLeft > 0)
        {
            careTicksLeft = Mathf.Max(0, careTicksLeft - delta);
        }
    }

    public override void CompTended(float quality, float maxQuality, int batchPosition = 0)
    {
        base.CompTended(quality, maxQuality, batchPosition);
        careTicksLeft = Mathf.Max(careTicksLeft, Mathf.RoundToInt(CareProps.careDurationHours * 2500f));
    }

    public override void CompExposeData()
    {
        base.CompExposeData();
        Scribe_Values.Look(ref careTicksLeft, "bioBatteryCareTicksLeft", 0);
    }

    public override string CompTipStringExtra
    {
        get
        {
            if (parent is not Hediff_BioBatteryDrain drain)
            {
                return null;
            }
            string text;
            if (drain.InRunningPod)
            {
                text = "BioBattery_TipDraining".Translate(drain.Severity.ToStringPercent("F0"),
                    (drain.Severity * Hediff_BioBatteryDrain.DrainDaysPerPawn).ToString("F1"));
            }
            else if (IsCaredFor)
            {
                float daysLeft = (1f - drain.Severity) * Hediff_BioBatteryDrain.RecoveryDays;
                text = "BioBattery_TipRecovering".Translate(drain.Severity.ToStringPercent("F0"),
                    daysLeft.ToString("F1"), careTicksLeft.ToStringTicksToPeriod());
            }
            else
            {
                text = "BioBattery_TipPaused".Translate(drain.Severity.ToStringPercent("F0"),
                    (drain.Severity * Hediff_BioBatteryDrain.DrainDaysPerPawn).ToString("F1"));
            }
            return text;
        }
    }
}
