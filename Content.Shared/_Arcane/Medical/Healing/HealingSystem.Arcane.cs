using Content.Arcane.Common.Medical.Skills;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;

namespace Content.Shared.Medical.Healing;

public sealed partial class HealingSystem
{
    private TimeSpan GetHealingDelay(Entity<HealingComponent> healing, EntityUid target, EntityUid user)
    {
        // a multiplier of 0 is the healing toolbox, which has no self heal penalty
        var delay = user != target || healing.Comp.SelfHealPenaltyMultiplier == 0f
            ? healing.Comp.Delay
            : healing.Comp.Delay * GetScaledHealingPenalty(target, healing.Comp.SelfHealPenaltyMultiplier);

        return delay * GetSkillTimeMultiplier(user);
    }

    private float GetSkillTimeMultiplier(EntityUid user)
    {
        var ev = new GetHealingTimeMultiplierEvent(1f);
        RaiseLocalEvent(user, ref ev);
        return ev.Multiplier;
    }

    private bool ApplyHealingBloodChange(EntityUid target, BloodstreamComponent? bloodstream, FixedPoint2 amount, out bool restored)
    {
        restored = TryTransfuse(target, bloodstream, amount, apply: true);
        return amount < 0 ? _bloodstreamSystem.TryModifyBloodLevel((target, bloodstream), amount) : restored;
    }

    private bool TryTransfuse(EntityUid target, BloodstreamComponent? bloodstream, FixedPoint2 amount, bool apply)
    {
        if (amount <= 0 || bloodstream == null || !bloodstream.BloodIncreaseEnabled ||
            bloodstream.BloodReferenceSolution.Volume <= 0 ||
            !_solutionContainerSystem.ResolveSolution(target, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var blood) ||
            blood.AvailableVolume <= 0)
            return false;

        // Work out the useful part of a full dose before limiting it by the remaining capacity.
        var reference = bloodstream.BloodReferenceSolution;
        var equilibrium = Math.Min(1f, bloodstream.MaxVolumeModifier);
        var ratio = (double) amount / (double) reference.Volume;
        Solution? dose = null;
        foreach (var (reagent, quantity) in reference)
        {
            var missing = quantity * equilibrium - blood.GetTotalPrototypeQuantity(reagent.Prototype);
            var add = FixedPoint2.Min(missing, quantity * ratio);
            if (add <= 0)
                continue;

            if (!apply)
                return true;

            (dose ??= new Solution()).AddReagent(reagent, add);
        }

        if (dose == null)
            return false;

        var budget = FixedPoint2.Min(amount, blood.AvailableVolume);
        if (dose.Volume > budget)
            dose = dose.SplitSolution(budget);

        foreach (var reagent in dose)
            blood.AddReagent(reagent);
        _solutionContainerSystem.UpdateChemicals(bloodstream.BloodSolution.Value, needsReactionsProcessing: false);
        return true;
    }

    private void RaiseAppliedHealing(EntityUid user)
    {
        var ev = new UserAppliedHealingEvent();
        RaiseLocalEvent(user, ref ev);
    }
}
