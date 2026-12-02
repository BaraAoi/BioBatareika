using RimWorld;
using UnityEngine;
using Verse;

namespace BioBatareika;

/// <summary>
/// Bio-drain hediff. While the pawn is inside a RUNNING bio-battery the pod itself
/// raises severity (see Building_BioBattery.TickInterval). Everywhere else the drain
/// slowly recovers (~60 days from full) — but ONLY under constant medical care:
/// with the vanilla HediffComp_TendDuration the treatment expires after 24 hours,
/// and recovery only progresses while the hediff is actively tended.
/// Recovering pawns also burn extra food (hungerRateFactor on every stage).
/// </summary>
public class Hediff_BioBatteryDrain : HediffWithComps
{
    public const float RecoveryDays = 60f;

    public HediffComp_TendDuration TendComp => this.TryGetComp<HediffComp_TendDuration>();

    public override void TickInterval(int delta)
    {
        base.TickInterval(delta);
        if (pawn == null || pawn.Dead || Severity <= 0f)
        {
            return;
        }
        bool inRunningPod = pawn.ParentHolder is Building_BioBattery pod && pod.IsRunning;
        if (inRunningPod)
        {
            return; // the pod drives severity while it runs
        }
        HediffComp_TendDuration tendComp = TendComp;
        if (tendComp == null || !tendComp.IsTended)
        {
            return; // no active treatment: recovery is paused
        }
        float recoverTicksTotal = Mathf.Max(1f, RecoveryDays * 60000f);
        Severity = Mathf.Max(0f, Severity - delta / recoverTicksTotal);
        if (Severity <= 0f)
        {
            pawn.health.RemoveHediff(this);
        }
    }
}
