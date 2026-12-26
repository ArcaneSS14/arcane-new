// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Conditions;
using Content.Medical.Shared.Surgery.Steps;
using Content.Medical.Shared.Traumas;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.FixedPoint;
using Robust.Shared.Network;

namespace Content.Arcane.Shared.Surgery;

public sealed partial class SurgeryBrainTreatmentSystem : EntitySystem
{
    [Dependency] private BodyPartSystem _parts = default!;
    [Dependency] private TraumaSystem _trauma = default!;
    [Dependency] private INetManager _net = default!;

    [SubscribeLocalEvent]
    private void OnStep(Entity<SurgeryBrainTreatmentComponent> ent, ref SurgeryStepEvent args)
    {
        if (!_net.IsServer)
            return;

        foreach (var brain in GetBrains(args.Part))
        {
            var remaining = brain.Comp.IntegrityCap * ent.Comp.HealFraction;
            foreach (var (key, damage) in brain.Comp.IntegrityModifiers.ToList())
            {
                if (remaining <= 0)
                    break;
                if (damage <= 0)
                    continue;

                var healed = FixedPoint2.Min(remaining, damage);
                _trauma.TryChangeOrganDamageModifier(brain.AsNullable(), -healed, key.Item2, key.Item1);
                remaining -= healed;
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnBotched(Entity<SurgeryBrainTreatmentComponent> ent, ref SurgeryStepBotchedEvent args)
    {
        if (!_net.IsServer)
            return;

        foreach (var brain in GetBrains(args.Part))
        {
            var damage = brain.Comp.IntegrityCap * ent.Comp.FailureDamageFraction;
            if (!_trauma.TryChangeOrganDamageModifier(brain.AsNullable(), damage, brain.Owner, nameof(SurgeryBrainTreatmentSystem)))
                _trauma.TryCreateOrganDamageModifier(brain.AsNullable(), damage, brain.Owner, nameof(SurgeryBrainTreatmentSystem));
        }

        // The Narcolepsy trait still supplies its effect as components in the destination.
#pragma warning disable CS0618
        EntityManager.AddComponents(args.Body, ProtoMan.Index(ent.Comp.FailureTrait).Components, false);
#pragma warning restore CS0618
    }

    [SubscribeLocalEvent]
    private void OnCompleteCheck(Entity<SurgeryBrainTreatmentComponent> ent, ref SurgeryStepCompleteCheckEvent args)
    {
        if (IsBrainDamaged(args.Part))
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnBrainDamagedValid(Entity<SurgeryBrainDamagedConditionComponent> ent, ref SurgeryValidEvent args)
    {
        if (!IsBrainDamaged(args.Part))
            args.Cancelled = true;
    }

    private bool IsBrainDamaged(EntityUid part)
        => GetBrains(part).Any(brain => brain.Comp.OrganIntegrity < brain.Comp.IntegrityCap);

    private IEnumerable<Entity<InternalChildOrganComponent>> GetBrains(EntityUid part)
    {
        if (!HasComp<BodyPartComponent>(part))
            yield break;

        foreach (var organ in _parts.GetPartOrgans(part).Values)
        {
            if (HasComp<BrainComponent>(organ) && TryComp<InternalChildOrganComponent>(organ, out var integrity))
                yield return (organ.Owner, integrity);
        }
    }
}
