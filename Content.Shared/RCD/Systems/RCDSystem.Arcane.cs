// Arcane-Start
using Content.Shared._Arcane.Mech;
using Content.Shared.ActionBlocker;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.RCD.Components;
using Content.Trauma.Common.Interaction;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared.RCD.Systems;

public sealed partial class RCDSystem
{
    [Dependency] private ActionBlockerSystem _mountedActionBlocker = default!;
    [Dependency] private MobStateSystem _mountedMobState = default!;
    [Dependency] private SharedUserInterfaceSystem _mountedUi = default!;

    private const float MountedRange = 3f;

    private void InitializeMountedRcd()
    {
        SubscribeLocalEvent<MechComponent, UserInteractAttemptEvent>(OnMountedInteraction);
        SubscribeLocalEvent<MechComponent, MountedRcdControlMessage>(OnMountedControl);
        SubscribeLocalEvent<MechComponent, MountedRcdBlueprintMessage>(OnMountedBlueprint);
    }

    private void OnMountedInteraction(Entity<MechComponent> ent, ref UserInteractAttemptEvent args)
    {
        if (!_net.IsServer || args.Handled ||
            ent.Comp.PilotSlot.ContainedEntity is not { } pilot ||
            ent.Comp.CurrentSelectedEquipment is not { } item ||
            !HasComp<MountedRcdComponent>(item) || !TryComp<RCDComponent>(item, out var rcd))
            return;

        if (GetMountedContext(item, ent.Owner, pilot, args.Target, out var mount))
        {
            args.Handled = true;
            TryStartOperation(item, rcd, pilot, args.ClickLocation, args.Target, ent.Owner, mount.BlueprintRevision);
        }
    }

    private void OnMountedControl(Entity<MechComponent> ent, ref MountedRcdControlMessage args)
    {
        if (!_net.IsServer || !TryGetEntity(args.Module, out var item) || item is not { } module ||
            !GetMountedContext(module, ent.Owner, args.Actor, null, out var mount) ||
            !TryComp<RCDComponent>(module, out var rcd))
            return;

        switch (args.Control)
        {
            case MountedRcdControl.OpenBlueprints:
                _mountedUi.TryOpenUi(ent.Owner, MountedRcdUiKey.Blueprints, args.Actor);
                break;
            case MountedRcdControl.Rotate:
                if (ProtoMan.Index(rcd.ProtoId).Rotation != RcdRotation.User)
                    break;
                rcd.ConstructionDirection = rcd.ConstructionDirection.ToAngle().RotateDir(Direction.West);
                mount.BlueprintRevision++;
                Dirty(module, rcd);
                break;
        }
    }

    private void OnMountedBlueprint(Entity<MechComponent> ent, ref MountedRcdBlueprintMessage args)
    {
        if (!_net.IsServer || !TryGetEntity(args.Module, out var item) || item is not { } module ||
            !GetMountedContext(module, ent.Owner, args.Actor, null, out var mount) ||
            !TryComp<RCDComponent>(module, out var rcd) || rcd.ProtoId == args.Prototype ||
            !rcd.AvailablePrototypes.Contains(args.Prototype) ||
            !ProtoMan.Resolve<RCDPrototype>(args.Prototype, out var prototype))
            return;

        rcd.ProtoId = args.Prototype;
        mount.BlueprintRevision++;
        Dirty(module, rcd);
        _adminLogger.Add(Content.Shared.Database.LogType.RCD, Content.Shared.Database.LogImpact.Low,
            $"{args.Actor} set mounted RCD mode to: {prototype.Mode} : {prototype.Prototype}");
    }

    private bool GetMountedContext(EntityUid tool, EntityUid mech, EntityUid pilot, EntityUid? target,
        out MountedRcdComponent mount)
    {
        mount = default!;
        if (!TryComp<MountedRcdComponent>(tool, out var found) ||
            !TryComp<MechEquipmentComponent>(tool, out var equipment) || equipment.EquipmentOwner != mech ||
            TerminatingOrDeleted(tool) || TerminatingOrDeleted(mech) ||
            !TryComp<MechComponent>(mech, out var chassis) || chassis.Broken || chassis.Integrity <= 0 ||
            chassis.Energy <= 0 || chassis.BatterySlot.ContainedEntity == null ||
            chassis.PilotSlot.ContainedEntity != pilot || chassis.CurrentSelectedEquipment != tool ||
            !chassis.EquipmentContainer.Contains(tool) || !_mountedMobState.IsAlive(pilot) ||
            !_mountedActionBlocker.CanComplexInteract(pilot) || !_mountedActionBlocker.CanInteract(pilot, target, mech))
            return false;

        mount = found;
        return true;
    }

    private bool IsMountedOperationStillValid(EntityUid tool, EntityUid host, uint revision, EntityUid pilot,
        EntityUid grid, MapGridComponent mapGrid, Vector2i position, EntityUid? target)
    {
        if (!GetMountedContext(tool, host, pilot, target, out var mount) || mount.BlueprintRevision != revision ||
            _transform.GetGrid(host) != grid)
            return false;

        if (target is not { } entity)
            return _interaction.InRangeUnobstructed(host, _mapSystem.GridTileToWorld(grid, mapGrid, position), MountedRange);

        return !TerminatingOrDeleted(entity) && !EntityManager.IsQueuedForDeletion(entity) &&
            _transform.GetGrid(entity) == grid &&
            _mapSystem.TileIndicesFor(grid, mapGrid, Transform(entity).Coordinates) == position &&
            _interaction.IsAccessible(host, entity) &&
            _interaction.InRangeUnobstructed(host, entity, MountedRange, overlapCheck: false);
    }
}
// Arcane-End
