// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Medical;
using Content.Arcane.Shared.Surgery;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Traumas;
using Content.Shared.Body.Components;
using Content.Shared.Body;
using Content.Shared.FixedPoint;
using Content.Shared.Medical;
using Content.Shared.Mobs.Systems;

namespace Content.Arcane.Server.Surgery;

public sealed partial class SurgeryBrainShockSystem : EntitySystem
{
    private const string BrainDamageId = "SurgicalRevival";

    [Dependency] private DefibrillatorSystem _defibrillator = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private TraumaSystem _trauma = default!;

    [SubscribeLocalEvent]
    private void OnStep(Entity<SurgeryRevivalStepComponent> ent, ref SurgeryStepEvent args)
    {
        if (!TryComp<DefibrillatorComponent>(args.Tool, out var defib))
            return;

        if (_defibrillator.Zap((args.Tool, defib), args.Body, args.User, ignoreRot: true) != args.Body)
            return;

        var revived = !_mobState.IsDead(args.Body);
        DamageBrain(args.Body,
            revived ? ent.Comp.SuccessBrainDamage : ent.Comp.FailureBrainDamage,
            revived ? ent.Comp.SuccessIntegrityFloor : ent.Comp.FailureIntegrityFloor);
    }

    // Like tgstation, the shock hurts the brain but never destroys it outright.
    private void DamageBrain(EntityUid body, FixedPoint2 damage, FixedPoint2 floor)
    {
        foreach (var brain in _body.GetOrgans<BrainComponent>(body))
        {
            if (!TryComp<InternalChildOrganComponent>(brain, out var organ))
                continue;
            var amount = FixedPoint2.Min(damage, organ.OrganIntegrity - floor);
            if (amount <= 0)
                continue;

            if (!_trauma.TryChangeOrganDamageModifier((brain.Owner, organ), amount, body, BrainDamageId))
                _trauma.TryCreateOrganDamageModifier((brain.Owner, organ), amount, body, BrainDamageId);
        }
    }
}
