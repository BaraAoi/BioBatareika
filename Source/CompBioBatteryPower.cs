using RimWorld;
using Verse;

namespace BioBatareika;

public class CompProperties_BioBatteryPower : CompProperties_Power
{
    public int powerPerOccupant = 2000;

    public float drainDaysPerPawn = 60f;

    public CompProperties_BioBatteryPower()
    {
        compClass = typeof(CompBioBatteryPower);
    }
}

/// <summary>
/// A CompPowerPlant that outputs power only while a living humanlike pawn is inside the pod.
/// Vanilla CompPowerPlant.CompTick calls UpdateDesiredPowerOutput every tick, which keeps
/// the power grid in sync automatically (flick switch, breakdowns, EMP etc. all work).
/// </summary>
public class CompBioBatteryPower : CompPowerPlant
{
    private CompProperties_BioBatteryPower BioProps => (CompProperties_BioBatteryPower)props;

    public override void UpdateDesiredPowerOutput()
    {
        if ((breakdownableComp != null && breakdownableComp.BrokenDown)
            || (refuelableComp != null && !refuelableComp.HasFuel)
            || (flickableComp != null && !flickableComp.SwitchIsOn)
            || (autoPoweredComp != null && !autoPoweredComp.WantsToBeOn)
            || !PowerOn)
        {
            PowerOutput = 0f;
            return;
        }

        Pawn occupant = ((Building_BioBattery)parent).ContainedThing as Pawn;
        PowerOutput = occupant != null && !occupant.Dead && occupant.RaceProps.Humanlike
            ? BioProps.powerPerOccupant
            : 0f;
    }
}
