// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.Implants;
using Content.Lavaland.Shared.Shuttles;
using Content.Lavaland.Shared.Shuttles.Components;
using Content.Shared.Popups;
using Content.Shared.Salvage.Expeditions;
using Content.Shared.Station.Systems;
using Content.Shared.Teleportation;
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

    [SubscribeLocalEvent]
    private void OnDockingConsoleInput(Entity<DockingConsoleComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Message is DockingConsoleFTLMessage or DockingConsoleShuttleCheckMessage)
            CheckConsoleAccess(ent.Owner, ref args);
    }

    [SubscribeLocalEvent]
    private void OnSalvageConsoleInput(Entity<SalvageExpeditionConsoleComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Message is ClaimSalvageMessage)
            CheckConsoleAccess(ent.Owner, ref args);
    }

    // Re-check the installed implant when the command arrives, not just when the window opens.
    private void CheckConsoleAccess(EntityUid console, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Cancelled || !HasComp<ExileImplantedComponent>(args.Actor))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("exile-implant-shuttle-console-locked"), console, args.Actor, PopupType.MediumCaution);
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
