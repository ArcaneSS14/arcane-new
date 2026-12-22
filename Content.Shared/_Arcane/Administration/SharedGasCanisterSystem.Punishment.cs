using Content.Shared._Arcane.Administration;
using Content.Shared.Atmos;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared.Atmos.Piping.Unary.Systems;

public abstract partial class SharedGasCanisterSystem
{
    [Dependency] private EntityQuery<PunishmentRestrictionComponent> _restrictionQuery = default!;
    [Dependency] private IGameTiming _restrictionTiming = default!;
    [Dependency] private SharedPopupSystem _restrictionPopup = default!;

    private bool BlockPunishmentCanisterAction(EntityUid user, GasMixture air)
    {
        if (!_restrictionQuery.TryComp(user, out var restriction) || !restriction.HardRestricted)
            return false;

        if (air.GetMoles(Gas.Plasma) <= Atmospherics.GasMinMoles && air.GetMoles(Gas.Tritium) <= Atmospherics.GasMinMoles)
            return false;

        if (_restrictionTiming.CurTime >= restriction.NextPopupTime)
        {
            restriction.NextPopupTime = _restrictionTiming.CurTime + PunishmentRestrictionComponent.PopupCooldown;
            _restrictionPopup.PopupEntity(Loc.GetString("punishment-restriction-blocked-action"), user, user);
        }
        return true;
    }
}
