using RimWorld;
using Verse;
using Verse.AI;

namespace BioBatareika;

/// <summary>
/// Right-click loading: select a colonist, click a loadable pawn.
/// - Downed pawns (prisoners, hostiles, guests, anyone non-colonist) are carried to the nearest pod.
/// - Standing prisoners and guests are ordered to walk into the pod themselves (vanilla
///   cryptosleep casket UX — carrying standing pawns is not a vanilla mechanic).
/// - Standing hostiles show a disabled hint: down them first.
/// </summary>
public class FloatMenuOptionProvider_BioBatteryLoad : FloatMenuOptionProvider
{
    protected override bool Drafted => true;

    protected override bool Undrafted => true;

    protected override bool Multiselect => false;

    protected override bool RequiresManipulation => true;

    protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        Pawn carrier = context.FirstSelectedPawn;
        if (carrier == null || clickedPawn == null || clickedPawn == carrier)
        {
            return null;
        }
        if (clickedPawn.Dead || !clickedPawn.Spawned || clickedPawn.IsColonist)
        {
            return null;
        }
        bool loadable = clickedPawn.Downed
            || clickedPawn.IsPrisonerOfColony
            || clickedPawn.HostFaction != null
            || (clickedPawn.Faction != null && clickedPawn.Faction.HostileTo(Faction.OfPlayer));
        if (!loadable)
        {
            return null;
        }

        if (clickedPawn.Downed)
        {
            TaggedString label = "BioBattery_CarryLabel".Translate(clickedPawn.LabelCap);
            Building_BioBattery pod = Building_BioBattery.FindBioBatteryFor(clickedPawn, carrier, ignoreOtherReservations: true);
            if (pod == null)
            {
                return new FloatMenuOption(label + " (" + "BioBattery_NoFreePod".Translate() + ")", null,
                    MenuOptionPriority.Default, null, clickedPawn);
            }
            if (!carrier.CanReserveAndReach(clickedPawn, PathEndMode.OnCell, Danger.Deadly, 1, -1, null, ignoreOtherReservations: true))
            {
                return new FloatMenuOption(label + " (" + "CannotReach".Translate() + ")", null,
                    MenuOptionPriority.Default, null, clickedPawn);
            }
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, delegate
            {
                Building_BioBattery pod2 = Building_BioBattery.FindBioBatteryFor(clickedPawn, carrier)
                    ?? Building_BioBattery.FindBioBatteryFor(clickedPawn, carrier, ignoreOtherReservations: true);
                if (pod2 == null)
                {
                    Messages.Message("BioBattery_CannotLoad".Translate() + ": " + "BioBattery_NoFreePod".Translate(),
                        clickedPawn, MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
                Job job = JobMaker.MakeJob(BioBatteryJobDefOf.BioBattery_LoadPawn, clickedPawn, pod2);
                job.count = 1;
                carrier.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.Default, null, clickedPawn), carrier, clickedPawn);
        }

        if (clickedPawn.IsPrisonerOfColony || clickedPawn.HostFaction != null)
        {
            TaggedString label = "BioBattery_SelfEnterLabel".Translate(clickedPawn.LabelCap);
            Building_BioBattery pod = Building_BioBattery.FindBioBatteryFor(clickedPawn, clickedPawn);
            if (pod == null)
            {
                return new FloatMenuOption(label + " (" + "BioBattery_NoFreePod".Translate() + ")", null,
                    MenuOptionPriority.Default, null, clickedPawn);
            }
            return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, delegate
            {
                Building_BioBattery pod2 = Building_BioBattery.FindBioBatteryFor(clickedPawn, clickedPawn)
                    ?? Building_BioBattery.FindBioBatteryFor(clickedPawn, clickedPawn, ignoreOtherReservations: true);
                if (pod2 == null)
                {
                    Messages.Message("BioBattery_CannotLoad".Translate() + ": " + "BioBattery_NoFreePod".Translate(),
                        clickedPawn, MessageTypeDefOf.RejectInput, historical: false);
                    return;
                }
                Job job = JobMaker.MakeJob(JobDefOf.EnterCryptosleepCasket, pod2);
                clickedPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, MenuOptionPriority.Default, null, clickedPawn), carrier, clickedPawn);
        }

        return new FloatMenuOption("BioBattery_CannotLoad".Translate() + ": " + "BioBattery_MustBeDowned".Translate(),
            null, MenuOptionPriority.Default, null, clickedPawn);
    }
}
