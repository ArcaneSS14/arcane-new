using Content.Shared._Arcane.Administration;
using Robust.Shared.Timing;

namespace Content.Shared.Chemistry.EntitySystems;

public sealed partial class SolutionTransferSystem
{
    [Dependency] private EntityQuery<PunishmentRestrictionComponent> _restrictionQuery = default!;
    [Dependency] private IGameTiming _restrictionTiming = default!;

    private bool BlockPunishmentTransfer(EntityUid user)
    {
        if (!_restrictionQuery.TryComp(user, out var restriction) || !restriction.HardRestricted)
            return false;

        if (_restrictionTiming.CurTime >= restriction.NextPopupTime)
        {
            restriction.NextPopupTime = _restrictionTiming.CurTime + PunishmentRestrictionComponent.PopupCooldown;
            _popup.PopupEntity(Loc.GetString("punishment-restriction-blocked-action"), user, user);
        }
        return true;
    }
}
