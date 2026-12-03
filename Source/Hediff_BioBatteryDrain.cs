using RimWorld;
using UnityEngine;
using Verse;

namespace BioBatareika;

/// <summary>
/// Bio-drain hediff. While the pawn is inside a RUNNING bio-battery the pod itself
/// raises severity (see Building_BioBattery.TickInterval). Everywhere else the drain
/// slowly recovers (~60 days from full severity) — but ONLY while the pawn is under
/// active medical care: each treatment (CompTended) grants 24 hours of care, and
/// recovery only progresses while care is active. The care window is tracked by
/// HediffComp_BioBatteryCare, independent from vanilla tend-timer internals.
/// </summary>
public class Hediff_BioBatteryDrain : HediffWithComps
{
    public const float DrainDaysPerPawn = 60f;

    public const float RecoveryDays = 60f;

    public HediffComp_BioBatteryCare CareComp => this.TryGetComp<HediffComp_BioBatteryCare>();

    public bool InRunningPod => pawn != null && pawn.ParentHolder is Building_BioBattery pod && pod.IsRunning;

    public override void TickInterval(int delta)
    {
        base.TickInterval(delta);
        if (pawn == null || pawn.Dead || Severity <= 0f)
        {
            return;
        }
        if (InRunningPod)
        {
            return; // the pod drives severity while it runs
        }
        HediffComp_BioBatteryCare careComp = CareComp;
        if (careComp == null || !careComp.IsCaredFor)
        {
            return; // no active care: recovery is paused
        }
        float recoverTicksTotal = Mathf.Max(1f, RecoveryDays * 60000f);
        Severity = Mathf.Max(0f, Severity - delta / recoverTicksTotal);
        if (Severity <= 0f)
        {
            pawn.health.RemoveHediff(this);
        }
    }
}
