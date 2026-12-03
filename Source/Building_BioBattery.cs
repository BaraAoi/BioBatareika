using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace BioBatareika;

/// <summary>
/// A cryptosleep-style casket that produces power while a living pawn sleeps inside.
/// Occupants are held in stasis (no needs, no aging) and wake up gently, without cryptosleep sickness.
///
/// Uses the vanilla CompPowerTrader (explicit compClass in XML — required: ThingDef.ConnectToPower
/// in 1.6 checks compClass == typeof(CompPowerTrader) exactly, so comp subclasses never connect
/// to the grid). The producer logic lives here, mirroring CompPowerPlant.
/// </summary>
public class Building_BioBattery : Building_CryptosleepCasket
{
    public const float DrainDaysPerPawn = 60f;

    private CompPowerTrader cachedPowerTrader;

    private Pawn Occupant => ContainedThing as Pawn;

    /// <summary>The pod is switched on, not broken down, and actively producing power.</summary>
    public bool IsRunning => cachedPowerTrader != null
        && cachedPowerTrader.PowerOn
        && cachedPowerTrader.PowerOutput > 0f;

    public override void SpawnSetup(Map map, bool respawningAfterLoad)
    {
        base.SpawnSetup(map, respawningAfterLoad);
        cachedPowerTrader = GetComp<CompPowerTrader>();
        UpdatePowerOutput();
    }

    /// <summary>
    /// Producer logic, mirroring vanilla CompPowerPlant: keeps PowerOn and PowerOutput in sync.
    /// Runs on TickInterval(delta) like vanilla Building_GrowthVat (buildings tick every 6-15 ticks).
    /// </summary>
    protected override void TickInterval(int delta)
    {
        base.TickInterval(delta);
        UpdatePowerOutput();
        Pawn occupant = Occupant;
        if (!IsRunning)
        {
            return; // pod not running: no drain while paused
        }
        if (occupant == null || occupant.Dead || !occupant.RaceProps.Humanlike)
        {
            return;
        }
        float drainTicksTotal = Mathf.Max(1f, DrainDaysPerPawn * 60000f);
        Hediff hediff = occupant.health.hediffSet.GetFirstHediffOfDef(BioBatteryHediffDefOf.BioBatteryDrain);
        if (hediff == null)
        {
            hediff = HediffMaker.MakeHediff(BioBatteryHediffDefOf.BioBatteryDrain, occupant);
            occupant.health.AddHediff(hediff);
        }
        hediff.Severity = Mathf.Min(1f, hediff.Severity + delta / drainTicksTotal);
        if (hediff.Severity >= 0.99999f)
        {
            DepleteOccupant(occupant, hediff);
        }
    }

    private void UpdatePowerOutput()
    {
        if (cachedPowerTrader == null)
        {
            return;
        }
        bool wantsToRun = !this.IsBrokenDown() && FlickUtility.WantsToBeOn(this);
        if (wantsToRun && !cachedPowerTrader.PowerOn)
        {
            // same guard as vanilla CompPowerPlant.PostSpawnSetup
            cachedPowerTrader.PowerOn = true;
        }
        Pawn occupant = Occupant;
        bool producing = wantsToRun
            && cachedPowerTrader.PowerOn
            && occupant != null
            && !occupant.Dead
            && occupant.RaceProps.Humanlike;
        cachedPowerTrader.PowerOutput = producing
            ? 0f - cachedPowerTrader.Props.PowerConsumption
            : 0f;
    }

    private void DepleteOccupant(Pawn pawn, Hediff drainHediff)
    {
        EjectContents();
        pawn.Kill(null, drainHediff);
        CompRottable rot = pawn.Corpse?.TryGetComp<CompRottable>();
        if (rot != null)
        {
            // the pod drained the body dry
            rot.RotProgress = rot.PropsRot.TicksToDessicated;
        }
        Messages.Message("BioBattery_Depleted".Translate(pawn.LabelCap), pawn,
            MessageTypeDefOf.NegativeEvent, historical: false);
    }

    public override string GetInspectString()
    {
        string text = base.GetInspectString();
        Pawn occupant = Occupant;
        if (occupant != null && !occupant.Dead)
        {
            Hediff hediff = occupant.health.hediffSet.GetFirstHediffOfDef(BioBatteryHediffDefOf.BioBatteryDrain);
            float severity = hediff?.Severity ?? 0f;
            float daysLeft = Mathf.Max(0f, (1f - severity) * DrainDaysPerPawn);
            if (!text.NullOrEmpty())
            {
                text += "\n";
            }
            text += "BioBattery_DrainInspect".Translate(severity.ToStringPercent("F0"), daysLeft.ToString("F1"));
        }
        return text;
    }

    /// <summary>
    /// Gentle eject: no cryptosickness, no slime — the bio-battery wakes people up nicely.
    /// Replicates Building_Casket.EjectContents (skipping the vanilla cryptosleep sickness).
    /// </summary>
    public override void EjectContents()
    {
        Pawn pawn = ContainedThing as Pawn;
        if (pawn != null && pawn.RaceProps.IsFlesh)
        {
            PawnComponentsUtility.AddComponentsForSpawn(pawn);
        }
        if (!Destroyed)
        {
            SoundDefOf.CryptosleepCasket_Eject.PlayOneShot(SoundInfo.InMap(new TargetInfo(Position, Map)));
        }
        innerContainer.TryDropAll(InteractionCell, Map, ThingPlaceMode.Near);
        contentsKnown = true;
        UpdatePowerOutput();
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo gizmo in base.GetGizmos())
        {
            yield return gizmo;
        }

        if (Faction == Faction.OfPlayer && !Destroyed && innerContainer.Count == 0)
        {
            Command_Target load = new Command_Target
            {
                defaultLabel = "BioBattery_LoadLabel".Translate(),
                defaultDesc = "BioBattery_LoadDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/LoadTransporter", reportFailure: false)
                       ?? ContentFinder<Texture2D>.Get("UI/Commands/PodEject"),
                targetingParams = new TargetingParameters
                {
                    canTargetPawns = true,
                    canTargetHumans = true,
                    canTargetAnimals = false,
                    canTargetMechs = false,
                    canTargetBuildings = false,
                    validator = delegate (TargetInfo t)
                    {
                        Pawn pawn = t.Thing as Pawn;
                        if (pawn == null || pawn.Dead || !pawn.Spawned || pawn.IsColonist)
                        {
                            return false;
                        }
                        // Prisoners, hostiles, guests and any downed pawn can be loaded.
                        return pawn.Downed
                            || pawn.IsPrisonerOfColony
                            || pawn.HostFaction != null
                            || pawn.Faction.HostileTo(Faction.OfPlayer);
                    }
                },
                action = delegate (LocalTargetInfo target)
                {
                    TryOrderLoad(target);
                }
            };
            yield return load;
        }
    }

    private void TryOrderLoad(LocalTargetInfo target)
    {
        Pawn takee = target.Thing as Pawn;
        if (takee == null || !Spawned)
        {
            return;
        }

        if (!takee.Downed)
        {
            if (takee.IsPrisonerOfColony || takee.HostFaction != null)
            {
                // Standing prisoners and guests walk themselves in — vanilla
                // cryptosleep UX (carrying standing pawns is not a vanilla mechanic).
                if (!takee.CanReach(this, PathEndMode.InteractionCell, Danger.Deadly))
                {
                    Messages.Message("BioBattery_CannotLoad".Translate() + ": " + "CannotUseNoPath".Translate(),
                        this, MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
                Job enterJob = JobMaker.MakeJob(JobDefOf.EnterCryptosleepCasket, this);
                takee.jobs.TryTakeOrderedJob(enterJob, JobTag.Misc);
                return;
            }
            Messages.Message("BioBattery_CannotLoad".Translate() + ": " + "BioBattery_MustBeDowned".Translate(),
                takee, MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        // Downed pawn: a colonist carries them to the pod.
        Pawn carrier = null;
        float bestDist = float.MaxValue;
        foreach (Pawn colonist in Map.mapPawns.FreeColonistsSpawned)
        {
            if (colonist.Downed || colonist.InMentalState)
            {
                continue;
            }
            if (!colonist.CanReserveAndReach(takee, PathEndMode.OnCell, Danger.Deadly, 1, -1, null, ignoreOtherReservations: true))
            {
                continue;
            }
            float dist = colonist.Position.DistanceToSquared(takee.Position);
            if (dist < bestDist)
            {
                bestDist = dist;
                carrier = colonist;
            }
        }

        if (carrier == null)
        {
            Messages.Message("BioBattery_CannotLoad".Translate() + ": " + "BioBattery_NoCarrier".Translate(),
                takee, MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        if (!carrier.CanReserveAndReach(this, PathEndMode.InteractionCell, Danger.Deadly, 1, -1, null, ignoreOtherReservations: true))
        {
            Messages.Message("BioBattery_CannotLoad".Translate() + ": " + "CannotReach".Translate(),
                this, MessageTypeDefOf.RejectInput, historical: false);
            return;
        }

        Job job = JobMaker.MakeJob(BioBatteryJobDefOf.BioBattery_LoadPawn, takee, this);
        job.count = 1;
        carrier.jobs.TryTakeOrderedJob(job, JobTag.Misc);
    }

    private static List<ThingDef> cachedBioBatteryDefs;

    /// <summary>
    /// Closest empty bio-battery the traveler can reach and reserve.
    /// Modeled after vanilla Building_CryptosleepCasket.FindCryptosleepCasketFor.
    /// </summary>
    public static Building_BioBattery FindBioBatteryFor(Pawn p, Pawn traveler, bool ignoreOtherReservations = false)
    {
        if (cachedBioBatteryDefs == null)
        {
            cachedBioBatteryDefs = DefDatabase<ThingDef>.AllDefs
                .Where(d => d.thingClass == typeof(Building_BioBattery)).ToList();
        }
        foreach (ThingDef def in cachedBioBatteryDefs)
        {
            bool queuing = KeyBindingDefOf.QueueOrder.IsDownEvent;
            Building_BioBattery pod = (Building_BioBattery)GenClosest.ClosestThingReachable(
                p.PositionHeld, p.MapHeld, ThingRequest.ForDef(def), PathEndMode.InteractionCell,
                TraverseParms.For(traveler), 9999f, Validator);
            if (pod != null)
            {
                return pod;
            }

            bool Validator(Thing x)
            {
                if (!((Building_BioBattery)x).HasAnyContents && (!queuing || !traveler.HasReserved(x)))
                {
                    return traveler.CanReserve(x, 1, -1, null, ignoreOtherReservations);
                }
                return false;
            }
        }
        return null;
    }
}

[DefOf]
public static class BioBatteryJobDefOf
{
    public static JobDef BioBattery_LoadPawn;

    static BioBatteryJobDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(BioBatteryJobDefOf));
    }
}

[DefOf]
public static class BioBatteryHediffDefOf
{
    public static HediffDef BioBatteryDrain;

    static BioBatteryHediffDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(BioBatteryHediffDefOf));
    }
}
