using Content.Goobstation.Common.BlockTeleport;
using Content.Goobstation.Shared.Teleportation.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Trauma.Shared.Heretic.Systems.PathSpecific.Blade;
using Robust.Shared.Network;

namespace Content.Arcane.Shared.Implants;

public sealed partial class BluespaceGroundingSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;

    public override void Initialize()
    {
        // Let existing restrictions decide before applying the implant's penalties.
        SubscribeLocalEvent<BluespaceGroundingComponent, TeleportAttemptEvent>(OnTeleportAttempt,
            after: [typeof(BlockTeleportSystem), typeof(SharedBladeArenaSystem)]);
    }

    private void OnTeleportAttempt(Entity<BluespaceGroundingComponent> ent, ref TeleportAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        args.Cancelled = true;
        _stun.TryUpdateParalyzeDuration(ent, ent.Comp.ParalyzeDuration);

        _popup.PopupEntity(Loc.GetString("bluespace-grounding-teleport-blocked"), ent, ent, PopupType.MediumCaution);

        if (_net.IsServer)
            SpawnAtPosition(ent.Comp.SparksEffect, Transform(ent).Coordinates);
    }
}
