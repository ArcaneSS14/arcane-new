// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Arcane.Shared.Surgery;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Effects.Step;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Robust.Shared.Prototypes;
using Content.Medical.Shared.Wounds;

namespace Content.Arcane.Server.Surgery;

public sealed partial class SurgeryTendWoundsFailureSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private WoundSystem _wounds = default!;

    [SubscribeLocalEvent]
    private void OnBotched(Entity<SurgeryTendWoundsEffectComponent> ent, ref SurgeryStepBotchedEvent args)
    {
        var damage = ent.Comp.Damage * -ent.Comp.FailureFlatMultiplier;
        foreach (var group in ent.Comp.AdditionalGroups.Prepend(ent.Comp.MainGroup))
        {
            var bonus = _wounds.GetWoundableSeverityPoint(args.Part, group, healable: true) * ent.Comp.HealMultiplier * ent.Comp.FailureSeverityMultiplier;
            damage += new DamageSpecifier(_prototypes.Index(group), bonus);
        }

        _damageable.ChangeDamage(args.Part, damage, ignoreResistances: true, origin: args.User);
    }
}
