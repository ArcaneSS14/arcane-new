using Content.Shared.Atmos;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Shared._Arcane.Administration;

/// <summary>
/// Common hard-restriction checks and feedback for base content and Arcane systems.
/// </summary>
public sealed partial class PunishmentRestrictionChecksSystem : EntitySystem
{
    [Dependency] private EntityQuery<PunishmentRestrictionComponent> _restrictions = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    /// <summary>
    /// Whether this body has hard-pacifism or D-class restrictions.
    /// </summary>
    public bool IsHardRestricted(EntityUid user)
    {
        return _restrictions.TryComp(user, out var restriction) && restriction.HardRestricted;
    }

    /// <summary>
    /// Rejects a hard-restricted action, optionally showing rate-limited feedback.
    /// </summary>
    public bool BlockAction(EntityUid user, bool showPopup = true)
    {
        if (!_restrictions.TryComp(user, out var restriction) || !restriction.HardRestricted)
            return false;

        if (showPopup)
            ShowBlockedPopup((user, restriction));
        return true;
    }

    /// <summary>
    /// Rejects manipulating a gas holder containing plasma or tritium.
    /// </summary>
    public bool BlockDangerousGas(EntityUid user, GasMixture air)
    {
        return HasDangerousGas(air) && BlockAction(user);
    }

    /// <summary>
    /// Whether a mixture contains a meaningful quantity of plasma or tritium.
    /// </summary>
    public static bool HasDangerousGas(GasMixture air)
    {
        return air.GetMoles(Gas.Plasma) > Atmospherics.GasMinMoles ||
            air.GetMoles(Gas.Tritium) > Atmospherics.GasMinMoles;
    }

    /// <summary>
    /// Shows restriction feedback at most once per body cooldown.
    /// </summary>
    public void ShowBlockedPopup(Entity<PunishmentRestrictionComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.NextPopupTime)
            return;

        ent.Comp.NextPopupTime = _timing.CurTime + PunishmentRestrictionComponent.PopupCooldown;
        _popup.PopupEntity(Loc.GetString("punishment-restriction-blocked-action"), ent, ent);
    }
}
