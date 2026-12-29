using Content.Arcane.Common.Medical.Wounds;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Traumas;
using Content.Medical.Shared.Wounds;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;

namespace Content.Arcane.Shared.Medical.Wounds;

public sealed partial class WoundTreatmentSystem : EntitySystem
{
    [Dependency] private WoundSystem _wounds = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private BodyBloodstreamSystem _bloodstream = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WoundableComponent, MedicalHealingEvent>(OnHealing);
        SubscribeLocalEvent<WoundableComponent, GetGroupedHealingDamageEvent>(OnGetGroupedHealingDamage);
        SubscribeLocalEvent<WoundableComponent, CheckRepairableWoundsEvent>(OnCheckRepairable);
        SubscribeLocalEvent<WoundableComponent, RepairWoundBleedingEvent>(OnRepairBleeding);
    }

    private void OnGetGroupedHealingDamage(Entity<WoundableComponent> part, ref GetGroupedHealingDamageEvent args)
    {
        if (!part.Comp.AllowWounds || part.Comp.Wounds is not { ContainedEntities.Count: > 0 } container)
            return;

        var wounds = new DamageSpecifier();
        foreach (var uid in container.ContainedEntities)
        {
            var wound = Comp<WoundComponent>(uid);
            var type = wound.DamageType;
            if (wound.IsScar || wound.WoundSeverityPoint <= 0 || !args.Group.DamageTypes.Contains(type)
                || !_wounds.CanHealWound((uid, wound)))
                continue;

            wounds.DamageDict[type] = wounds.DamageDict.GetValueOrDefault(type) + wound.WoundSeverityPoint;
        }

        // A typed heal treats the raw damage and the wounds together, not as two separate costs.
        foreach (var (type, severity) in wounds.DamageDict)
            args.Damage.DamageDict[type] = FixedPoint2.Max(args.Damage.DamageDict.GetValueOrDefault(type), severity);
    }

    private void OnCheckRepairable(Entity<WoundableComponent> part, ref CheckRepairableWoundsEvent args)
    {
        foreach (var wound in _wounds.GetWoundableWounds(part.AsNullable()))
        {
            var canStopLeak = args.CanStopBleeding && TryComp<BleedInflicterComponent>(wound, out var bleed)
                && bleed.IsBleeding && bleed.BleedingAmount > 0;
            if (!canStopLeak && !(args.Healing.DamageDict.GetValueOrDefault(wound.Comp.DamageType) < 0
                && wound.Comp.WoundSeverityPoint > 0 && _wounds.CanHealWound(wound)))
                continue;

            args.Repairable = true;
            return;
        }
    }

    private void OnRepairBleeding(Entity<WoundableComponent> part, ref RepairWoundBleedingEvent args)
    {
        foreach (var wound in _wounds.GetWoundableWounds(part.AsNullable()))
        {
            if (args.Remaining <= 0)
                break;

            if (!TryComp<BleedInflicterComponent>(wound, out var bleed))
                continue;

            var spent = _bloodstream.ReduceWoundBleedingByBudget((wound.Owner, bleed), args.Remaining);
            args.Remaining -= spent;
            if (spent > 0 && bleed.BleedingAmount <= 0)
            {
                // Healing runs in this same pass, before the next bloodstream update.
                bleed.IsBleeding = false;
                DirtyField(wound, bleed, nameof(BleedInflicterComponent.IsBleeding));
            }
        }
    }

    public DamageSpecifier GetDamage(Entity<WoundableComponent> part, DamageSpecifier? damage = null)
    {
        damage ??= new DamageSpecifier();
        foreach (var wound in _wounds.GetWoundableWounds(part.AsNullable()))
        {
            var type = wound.Comp.DamageType;
            damage.DamageDict[type] = damage.DamageDict.GetValueOrDefault(type) + wound.Comp.WoundSeverityPoint;
        }

        return damage;
    }

    private void OnHealing(Entity<WoundableComponent> ent, ref MedicalHealingEvent args)
    {
        var before = GetDamage(ent);
        var raw = _damage.ChangeDamage(ent.Owner, args.Damage, true, origin: args.User,
            ignoreBlockers: args.IgnoreBlockers);
        var after = GetDamage(ent);
        var consumed = new DamageSpecifier(raw);
        foreach (var (type, amount) in before.DamageDict)
        {
            var change = after.DamageDict.GetValueOrDefault(type) - amount;
            if (change < 0)
                consumed.DamageDict[type] = FixedPoint2.Min(consumed.DamageDict.GetValueOrDefault(type), change);
        }

        // The same dose heals both representations; count their maximum, not their sum.
        args.Consumed = consumed;
    }
}
