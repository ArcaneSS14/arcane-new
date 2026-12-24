using Content.Arcane.Common.Medical.Skills;
using Content.Shared.Body.Components;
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

    private FixedPoint2 GetBloodChange(EntityUid target, BloodstreamComponent? bloodstream, FixedPoint2 amount)
    {
        if (amount <= 0)
            return amount;

        if (bloodstream == null || !bloodstream.BloodIncreaseEnabled ||
            !_solutionContainerSystem.ResolveSolution(target, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var blood))
            return FixedPoint2.Zero;

        // A transfusion can only use free space. Never displace medication or other reagents.
        return FixedPoint2.Max(FixedPoint2.Zero, FixedPoint2.Min(amount, blood.AvailableVolume));
    }

    private FixedPoint2 GetBloodVolume(EntityUid target, BloodstreamComponent? bloodstream)
    {
        if (bloodstream == null ||
            !_solutionContainerSystem.ResolveSolution(target, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var blood))
            return FixedPoint2.Zero;

        // Other reagents and excess blood cannot make up for a missing blood constituent.
        var volume = FixedPoint2.Zero;
        foreach (var (reagent, quantity) in bloodstream.BloodReferenceSolution.Contents)
            volume += FixedPoint2.Min(quantity, blood.GetTotalPrototypeQuantity(reagent.Prototype));

        return volume;
    }

    private void RaiseAppliedHealing(EntityUid user)
    {
        var ev = new UserAppliedHealingEvent();
        RaiseLocalEvent(user, ref ev);
    }
}
