// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.AlertLevel;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Emag.Systems;

namespace Content.Server.Cargo.Systems;

/// <summary>
/// Trauma - methods for cargo order restrictions and destinations
/// </summary>
public sealed partial class CargoSystem
{
    [Dependency] private AlertLevelSystem _alertLevel = default!;

    private List<(string, NetEntity)> _dests = new();

    /// <summary>
    /// Check that the user has the account's approve access.
    /// Does nothing when emagged with an access breaker or for access-ignoring consoles.
    /// </summary>
    public bool CheckAccessPopup(Entity<CargoOrderConsoleComponent> ent, EntityUid user, CargoAccountPrototype account)
    {
        if (ent.Comp.IgnoreAccess || _emag.CheckFlag(ent, EmagType.Access) || _accessReaderSystem.UserHasAccess(user, account.ApproveAccess))
            return true;

        _popup.PopupCursor(Loc.GetString("cargo-console-order-not-allowed"), user);
        PlayDenySound(ent, ent.Comp);
        return false;
    }

    // Arcane-Edit-Start
    /// <summary>
    /// Checks the configured product alternatives independently of the account's approval access.
    /// </summary>
    public bool CheckProductRestrictionsPopup(Entity<CargoOrderConsoleComponent> ent, EntityUid user, CargoProductPrototype product, EntityUid station)
    {
        if (product.RequiredAlerts == null && product.RequiredAccess == null)
            return true;

        if (product.RequiredAlerts is { } alerts &&
            (_emag.CheckFlag(ent, EmagType.Interaction) ||
             _alertLevel.TryGetLevel(station, out var level) && alerts.Contains(level.Value)))
            return true;

        if (product.RequiredAccess is { Count: > 0 } access && access.Overlaps(_accessReaderSystem.FindAccessTags(user)))
            return true;

        _popup.PopupCursor(Loc.GetString(product.RequiredAccess == null
            ? "cargo-console-alert-level"
            : "cargo-console-product-restriction-denied"), user);
        PlayDenySound(ent, ent.Comp);
        return false;
    }
    // Arcane-Edit-End

    public List<(string, NetEntity)> GetDestinations(EntityUid console)
    {
        _dests.Clear();
        var map = Transform(console).MapID;

        var atsQuery = EntityQueryEnumerator<TradeStationComponent, TransformComponent>();
        while (atsQuery.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != map)
                continue;

            var meta = MetaData(uid);
            _dests.Add((Name(uid, meta), GetNetEntity(uid, meta)));
        }

        var query = EntityQueryEnumerator<CargoTelepadComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != map)
                continue;

            var meta = MetaData(uid);
            _dests.Add((Name(uid, meta), GetNetEntity(uid, meta)));
        }

        return _dests;
    }
}
