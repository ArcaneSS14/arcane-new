using Content.Shared.Damage;
using Content.Shared.FixedPoint;

namespace Content.Arcane.Common.Medical.Wounds;

/// <summary>
/// Checks for a wound or active leak this repair pass can treat.
/// </summary>
[ByRefEvent]
public record struct CheckRepairableWoundsEvent(DamageSpecifier Healing, bool CanStopBleeding, bool Repairable = false);

/// <summary>
/// Spends the remaining bleed-stop budget on this limb, returning any unused amount.
/// </summary>
[ByRefEvent]
public record struct RepairWoundBleedingEvent(FixedPoint2 Remaining);
