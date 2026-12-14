// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Common.Teleportation;
using Content.Arcane.Shared.Implants;
using Content.Shared.Popups;
using Content.Shared.Station.Systems;
using Content.Trauma.Shared.Gateway;

namespace Content.Arcane.Server.Implants;

public sealed partial class ExileImplantSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private StationSystem _station = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GatewayComponent, PortalTeleportAttemptEvent>(OnPortalTeleportAttempt);
    }

    private void OnPortalTeleportAttempt(Entity<GatewayComponent> ent, ref PortalTeleportAttemptEvent args)
    {
        if (args.Cancelled
            || _station.GetOwningStation(ent.Owner) == null
            || FindExile(args.Subject) is not { } exile)
            return;

        args.Cancelled = true;
        _popup.PopupEntity(Loc.GetString("exile-implant-gateway-blocked"), exile, exile, PopupType.MediumCaution);
    }

    // Covers exiles carried in containers or buckled to the entity going through.
    private EntityUid? FindExile(EntityUid uid)
    {
        if (HasComp<ExileImplantedComponent>(uid))
            return uid;

        var children = Transform(uid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (FindExile(child) is { } exile)
                return exile;
        }

        return null;
    }
}
