using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace BioBatareika;

/// <summary>
/// Carry a pawn (prisoner / hostile / downed) and stuff them into the bio-battery,
/// modeled after JobDriver_CarryToCryptosleepCasket.
/// </summary>
public class JobDriver_LoadIntoBioBattery : JobDriver
{
    private const TargetIndex TakeeInd = TargetIndex.A;
    private const TargetIndex PodInd = TargetIndex.B;

    private Pawn Takee => (Pawn)job.GetTarget(TakeeInd).Thing;

    private Building_BioBattery Pod => (Building_BioBattery)job.GetTarget(PodInd).Thing;

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(Takee, job, 1, -1, null, errorOnFailed)
            && pawn.Reserve(Pod, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDestroyedOrNull(TakeeInd);
        this.FailOnDestroyedOrNull(PodInd);
        this.FailOnAggroMentalState(TakeeInd);
        this.FailOn(() => !Pod.Accepts(Takee));

        Toil goToTakee = Toils_Goto.GotoThing(TakeeInd, PathEndMode.OnCell)
            .FailOnDestroyedNullOrForbidden(TakeeInd)
            .FailOnDespawnedNullOrForbidden(PodInd)
            .FailOn(() => Pod.GetDirectlyHeldThings().Count > 0)
            .FailOn(() => !pawn.CanReach(Takee, PathEndMode.OnCell, Danger.Deadly))
            .FailOnSomeonePhysicallyInteracting(TakeeInd);

        Toil startCarryingTakee = Toils_Haul.StartCarryThing(TakeeInd);
        Toil goToPod = Toils_Goto.GotoThing(PodInd, PathEndMode.InteractionCell);

        yield return Toils_Jump.JumpIf(goToPod, () => pawn.IsCarryingPawn(Takee));
        yield return goToTakee;
        yield return startCarryingTakee;
        yield return goToPod;

        Toil wait = Toils_General.Wait(500, PodInd);
        wait.FailOnCannotTouch(PodInd, PathEndMode.InteractionCell);
        wait.WithProgressBarToilDelay(PodInd);
        yield return wait;

        Toil put = ToilMaker.MakeToil("MakeNewToils");
        put.initAction = delegate
        {
            Pod.TryAcceptThing(Takee, allowSpecialEffects: true);
        };
        put.defaultCompleteMode = ToilCompleteMode.Instant;
        yield return put;
    }
}
