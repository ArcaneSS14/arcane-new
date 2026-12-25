// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Charges.Systems;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Gibbing;
using Content.Shared.Interaction.Events;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Random.Helpers;
using Content.Shared.Tag;
using Content.Shared.Wall;
using Content.Trauma.Shared.Standing;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Trauma.Shared.Teleportation;

public sealed partial class ExperimentalTeleporterSystem : EntitySystem
{
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedChargesSystem _charges = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private TelefragSystem _telefrag = default!;
    [Dependency] private TeleportSystem _teleport = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private EntityQuery<WallComponent> _wallQuery = default!;

    public static readonly ProtoId<TagPrototype> DirectionalTag = "Directional";

    private List<EntityUid> _gibQueue = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ExperimentalTeleporterComponent, UseInHandEvent>(OnUse);
    }

    public override void Update(float frameTime)
    {
        base.Initialize();

        foreach (var uid in _gibQueue)
        {
            _gibbing.Gib(uid);
        }
        _gibQueue.Clear();
    }

    private void OnUse(Entity<ExperimentalTeleporterComponent> ent, ref UseInHandEvent args)
    {
        var user = args.User;
        var initialCharges = _charges.GetCurrentCharges(ent.Owner); // Arcane
        if (initialCharges <= 0 // Arcane-Edit: _charges.IsEmpty(ent.Owner) > initialCharges <= 0
            || (_container.IsEntityInContainer(user)
                && !_container.TryRemoveFromContainer(user)))
            return;

        var xform = Transform(user);
        var oldCoords = xform.Coordinates.SnapToGrid(EntityManager);
        var rand = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(ent));
        var range = rand.Next(ent.Comp.MinTeleportRange, ent.Comp.MaxTeleportRange);
        var offset = xform.LocalRotation.ToWorldVec().Normalized();
        var direction = xform.LocalRotation.GetDir().ToVec();
        var newOffset = offset + direction * range;

        var coords = xform.Coordinates.Offset(newOffset).SnapToGrid(EntityManager);

        // Arcane-Edit-Start: Require a charge-consuming landing before attempting emergency hops
        if (!Teleport(user, ent, coords, oldCoords) || !TryCheckWall(xform.Coordinates.SnapToGrid(EntityManager)))
            return;

        EmergencyTeleportation((user, xform), ent, rand, oldCoords, newOffset, initialCharges - 1);
        // Arcane-Edit-End
    }

    // Arcane-Edit-Start: Emergency attempts share the original charge bank and first landing origin
    private void EmergencyTeleportation(Entity<TransformComponent> user, Entity<ExperimentalTeleporterComponent> ent, IRobustRandom rand, EntityCoordinates oldCoords, Vector2 offset, int remainingAttempts)
    {
        var origin = user.Comp.Coordinates;
        for (var attempt = 0; attempt < remainingAttempts && !_charges.IsEmpty(ent.Owner); attempt++)
        {
            var newOffset = offset + RandomEmergencyOffset(ent, rand, offset);
            var coords = origin.Offset(newOffset).SnapToGrid(EntityManager);

            if (!Teleport(user, ent, coords, oldCoords))
                return;

            if (TryCheckWall(user.Comp.Coordinates.SnapToGrid(EntityManager)))
                continue;

            _popup.PopupEntity("Emergency teleport saved your life!", ent, user, PopupType.LargeCaution);
            return;
        }

        if (!_charges.IsEmpty(ent.Owner))
            return;

        // has to be defered because of interaction system's expectations that the user isn't being deleted
        _popup.PopupEntity("Teleporter malfunction", ent, user, PopupType.LargeCaution);
        _gibQueue.Add(user.Owner);
    }
    // Arcane-Edit-End

    private bool Teleport(EntityUid user, Entity<ExperimentalTeleporterComponent> ent, EntityCoordinates coords, EntityCoordinates oldCoords) // Arcane-Edit: void > bool
    {
        var sound = ent.Comp.TeleportSound;
        if (!_teleport.Teleport(user, coords, sound, user))
            return false; // Arcane-Edit: return > return false

        _telefrag.DoTelefrag(user, coords, TimeSpan.Zero);
        SpawnEffects(ent.Comp, coords, oldCoords);
        return _charges.TryUseCharge(ent.Owner); // Arcane-Edit: Ignore charge result > return charge result
    }

    private void SpawnEffects(ExperimentalTeleporterComponent comp, EntityCoordinates coords, EntityCoordinates oldCoords)
    {
        PredictedSpawnAtPosition(comp.TeleportInEffect, coords);
        PredictedSpawnAtPosition(comp.TeleportOutEffect, oldCoords);
    }

    private bool TryCheckWall(EntityCoordinates coords)
    {
        if (!_turf.TryGetTileRef(coords, out var tile)
            || !TryComp<MapGridComponent>(tile.Value.GridUid, out var mapGridComponent))
            return false;

        var anchoredEntities = _map.GetAnchoredEntities(tile.Value.GridUid, mapGridComponent, coords);
        foreach (var x in anchoredEntities)
        {
            if (_wallQuery.HasComp(x) && !_tag.HasTag(x, DirectionalTag))
                return true;
        }

        return false;
    }

    private Vector2 RandomEmergencyOffset(Entity<ExperimentalTeleporterComponent> ent, IRobustRandom rand, Vector2 offset)
    {
        if (ent.Comp.RandomRotations.Count == 0)
            return Vector2.Zero;

        var length = ent.Comp.EmergencyLength;
        var rotation = rand.Pick(ent.Comp.RandomRotations);
        return rotation.RotateVec(offset.Normalized() * length);
    }
}
