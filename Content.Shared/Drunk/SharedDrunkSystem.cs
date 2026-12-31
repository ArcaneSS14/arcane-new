using Content.Shared.StatusEffectNew;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Prototypes;

namespace Content.Shared.Drunk;

public abstract partial class SharedDrunkSystem : EntitySystem
{
    public static EntProtoId Drunk = "StatusEffectDrunk";

    [Dependency] protected StatusEffectsSystem Status = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<LightweightDrunkComponent, DrunkEvent>(OnLightweightDrinking);
        SubscribeLocalEvent<DrunkennessModifierComponent, DrunkEvent>(OnDrunkennessModifier); // Arcane
    }

    public void TryApplyDrunkenness(EntityUid uid, TimeSpan boozePower)
    {
        var ev = new DrunkEvent(boozePower);
        RaiseLocalEvent(uid, ref ev);

        Status.TryAddStatusEffectDuration(uid, Drunk, ev.Duration * ev.DurationMultiplier); // Arcane-Edit: Accumulate multipliers before rounding duration
    }

    public void TryRemoveDrunkenness(EntityUid uid)
    {
        Status.TryRemoveStatusEffect(uid, Drunk);
    }

    public void TryRemoveDrunkennessTime(EntityUid uid, TimeSpan boozePower)
    {
        Status.TryAddTime(uid, Drunk, - boozePower);
    }

    private void OnLightweightDrinking(Entity<LightweightDrunkComponent> entity, ref DrunkEvent args)
    {
        args.DurationMultiplier *= entity.Comp.BoozeStrengthMultiplier; // Arcane-Edit: Duration > DurationMultiplier
    }

    // Arcane-Start
    private void OnDrunkennessModifier(Entity<DrunkennessModifierComponent> entity, ref DrunkEvent args)
    {
        args.DurationMultiplier *= entity.Comp.DurationMultiplier;
    }
    // Arcane-End

    [ByRefEvent]
    public record struct DrunkEvent(TimeSpan Duration, double DurationMultiplier = 1d); // Arcane-Edit: Accumulate multipliers
}
