using Content.Shared._Arcane.Administration;
using Content.Shared.Mobs.Components;

namespace Content.Shared.Nutrition.EntitySystems;

public sealed partial class IngestionSystem
{
    [Dependency] private EntityQuery<PunishmentRestrictionComponent> _restrictionQuery = default!;

    private bool BlockPunishmentFeeding(EntityUid user, EntityUid target, bool showPopup)
    {
        if (user == target || !_restrictionQuery.TryComp(user, out var restriction) ||
            !restriction.HardRestricted || !HasComp<MobStateComponent>(target))
            return false;

        if (showPopup && _timing.CurTime >= restriction.NextPopupTime)
        {
            restriction.NextPopupTime = _timing.CurTime + PunishmentRestrictionComponent.PopupCooldown;
            _popup.PopupEntity(Loc.GetString("punishment-restriction-blocked-action"), user, user);
        }
        return true;
    }
}
