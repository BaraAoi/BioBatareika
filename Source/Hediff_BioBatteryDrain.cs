using RimWorld;
using UnityEngine;
using Verse;

namespace BioBatareika;

/// <summary>
/// Bio-drain hediff: while the pawn is inside a RUNNING bio-battery the pod itself
/// raises severity (see Building_BioBattery.TickInterval). Everywhere else — including
/// inside a switched-off pod — the drain slowly recovers (~30 days from full severity).
/// </summary>
public class Hediff_BioBatteryDrain : Hediff
{
    private const float RecoveryDays = 30f;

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
        float recoverTicksTotal = Mathf.Max(1f, RecoveryDays * 60000f);
        Severity = Mathf.Max(0f, Severity - delta / recoverTicksTotal);
        if (Severity <= 0f)
        {
            pawn.health.RemoveHediff(this);
        }
    }
}
