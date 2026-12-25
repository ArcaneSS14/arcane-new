using System.Linq;
using Content.Arcane.Common.Medical.Wounds;
using Content.Medical.Common.Targeting;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.FixedPoint;

namespace Content.Shared.Repairable;

public sealed partial class RepairableSystem
{
    [Dependency] private BodySystem _body = default!;

    private bool IsRepairableBody(Entity<RepairableComponent> ent)
    {
        return HasComp<BodyComponent>(ent) && ent.Comp.Damage != null;
    }

    /// <summary>
    /// Returns false when no limb of the body has anything this repair can heal.
    /// </summary>
    private bool CanRepairBody(Entity<RepairableComponent> ent)
    {
        if (!IsRepairableBody(ent) || ent.Comp.Damage is not {} damage)
            return true;

        foreach (var part in _body.GetExternalOrgans(ent.Owner))
        {
            var partDamage = _damageableSystem.GetAllDamage(part.Owner);
            if (damage.DamageDict.Any(pair => pair.Value < 0 && partDamage.DamageDict.GetValueOrDefault(pair.Key) > 0))
                return true;

            var woundEv = new CheckRepairableWoundsEvent(damage, ent.Comp.BleedStopAmount > 0f);
            RaiseLocalEvent(part.Owner, ref woundEv);
            if (woundEv.Repairable)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Repairs the limb the user targets first, then the rest of the body.
    /// Returns true while there is still damage left to repair.
    /// </summary>
    private bool TryRepairBody(Entity<RepairableComponent> ent, EntityUid user)
    {
        if (!IsRepairableBody(ent) || ent.Comp.Damage is not {} damage)
            return false;

        var parts = new List<EntityUid>();
        var partEv = new GetTargetedPartEvent(ent.Owner);
        RaiseLocalEvent(user, ref partEv);
        if (partEv.Part is {} targeted)
            parts.Add(targeted);

        foreach (var limb in _body.GetExternalOrgans(ent.Owner))
        {
            if (!parts.Contains(limb.Owner))
                parts.Add(limb.Owner);
        }

        var bleedStart = FixedPoint2.New(ent.Comp.BleedStopAmount);
        var bleedBudget = bleedStart;
        foreach (var part in parts)
        {
            if (bleedBudget <= 0)
                break;

            var bleedEv = new RepairWoundBleedingEvent(bleedBudget);
            RaiseLocalEvent(part, ref bleedEv);
            bleedBudget = bleedEv.Remaining;
        }

        var bleedReduced = bleedBudget < bleedStart;

        var healingLeft = damage;
        var healedTotal = new DamageSpecifier();
        foreach (var part in parts)
        {
            if (healingLeft.GetTotal() >= 0)
                break;

            var treatment = new MedicalHealingEvent(healingLeft, user, ignoreBlockers: false);
            RaiseLocalEvent(part, ref treatment);
            var damageChanged = treatment.Consumed ?? _damageableSystem.ChangeDamage(part, healingLeft, true, false, origin: user);
            healedTotal -= damageChanged;
            healingLeft -= damageChanged;
        }

        _adminLogger.Add(LogType.Healed, $"{ToPrettyString(user):user} repaired {ToPrettyString(ent.Owner):target} by {healedTotal.GetTotal()}");

        return (healedTotal.GetTotal() > 0 || bleedReduced) && CanRepairBody(ent);
    }
}
