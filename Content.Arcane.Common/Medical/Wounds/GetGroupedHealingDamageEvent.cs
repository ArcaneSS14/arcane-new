using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;

namespace Content.Arcane.Common.Medical.Wounds;

/// <summary>
/// Raised on a part before distributing a medicine's healing budget. Damage starts with the
/// positive raw damage in Group; listeners may increase those targets to cover treatable wounds.
/// </summary>
[ByRefEvent]
public readonly record struct GetGroupedHealingDamageEvent(DamageGroupPrototype Group, DamageSpecifier Damage);
