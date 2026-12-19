using Content.Arcane.Shared.Vehicles;
using Content.Goobstation.Shared.Vehicles;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.Atmos;
using Content.Shared.Audio;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Trauma.Common.TileMovement;
using Robust.Shared.Containers;
using Robust.Shared.Physics.Components;

namespace Content.Arcane.Server.Vehicles;

public sealed partial class PitbikeSystem : EntitySystem
{
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private ItemSlotsSystem _slots = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private OpenableSystem _caps = default!;
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private PuddleSystem _puddles = default!;
    [Dependency] private SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    private const string Tank = "tank";

    public override void Initialize()
    {
        base.Initialize();
        InitializeImpact();
        SubscribeLocalEvent<PitbikeComponent, PitbikeIgnitionEvent>(OnIgnition);
        SubscribeLocalEvent<PitbikeComponent, EntRemovedFromContainerMessage>(OnKeyRemoved);
        SubscribeLocalEvent<PitbikeComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<PitbikeComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<PitbikeComponent, OpenableOpenedEvent>(OnCapOpened);
        SubscribeLocalEvent<PitbikeComponent, OpenableClosedEvent>(OnCapClosed);
    }

    private void OnMapInit(Entity<PitbikeComponent> bike, ref MapInitEvent args)
    {
        if (!_caps.IsClosed(bike.Owner))
            EnsureComp<PitbikeOpenFuelCapComponent>(bike.Owner);
    }

    private void OnCapOpened(Entity<PitbikeComponent> bike, ref OpenableOpenedEvent args)
        => EnsureComp<PitbikeOpenFuelCapComponent>(bike.Owner);

    private void OnCapClosed(Entity<PitbikeComponent> bike, ref OpenableClosedEvent args)
        => RemComp<PitbikeOpenFuelCapComponent>(bike.Owner);

    private void OnIgnition(Entity<PitbikeComponent> bike, ref PitbikeIgnitionEvent args)
    {
        if (!_actionBlocker.CanInteract(args.User, bike.Owner)
            || !_interaction.InRangeUnobstructed(args.User, bike.Owner)
            || !TryComp<VehicleComponent>(bike.Owner, out var vehicle))
            return;

        if (vehicle.EngineRunning)
        {
            SetRunning(bike, false);
            return;
        }

        string? failure = null;
        if (_slots.GetItemOrNull(bike.Owner, bike.Comp.IgnitionSlot) == null)
            failure = "pitbike-no-key";
        else if (IsImpactDisabled(bike.Owner))
            failure = "pitbike-broken";
        else if (!_solutions.TryGetSolution(bike.Owner, Tank, out _, out var solution)
            || solution.GetTotalPrototypeQuantity(PitbikeIgnitionSystem.Fuel) < bike.Comp.Reserve + bike.Comp.FuelPerSecond)
            failure = "pitbike-low-fuel";

        if (failure != null)
        {
            _popup.PopupEntity(Loc.GetString(failure), bike.Owner, args.User);
            return;
        }

        SetRunning(bike, true);
    }

    private void OnKeyRemoved(Entity<PitbikeComponent> bike, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == bike.Comp.IgnitionSlot)
            SetRunning(bike, false);
    }

    private void SetRunning(Entity<PitbikeComponent> bike, bool running)
    {
        if (!TryComp<VehicleComponent>(bike.Owner, out var vehicle) || TerminatingOrDeleted(bike.Owner))
            return;

        if (vehicle.EngineRunning != running)
        {
            vehicle.EngineRunning = running;
            Dirty(bike.Owner, vehicle);

            // Unlike an automatic key slot, turning the ignition off leaves the rider seated.
            if (vehicle.Driver is { } driver)
            {
                if (running)
                {
                    _mover.SetRelay(driver, bike.Owner);
                    if (HasComp<TileMovementComponent>(driver))
                        EnsureComp<TileMovementComponent>(bike.Owner);
                }
                else
                {
                    if (TryComp<RelayInputMoverComponent>(driver, out var relay) && relay.RelayEntity == bike.Owner)
                        RemComp(driver, relay);
                    RemComp<TileMovementComponent>(bike.Owner);
                }
            }
        }

        if (running)
        {
            EnsureComp<PitbikeRunningComponent>(bike.Owner);
            return;
        }

        RemComp<PitbikeRunningComponent>(bike.Owner);
        _ambient.SetAmbience(bike.Owner, false);
        _appearance.SetData(bike.Owner, VehicleState.Animated, false);
    }

    private void OnExamine(Entity<PitbikeComponent> bike, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !TryComp<VehicleComponent>(bike.Owner, out var vehicle))
            return;

        args.PushMarkup(Loc.GetString("pitbike-controls"));
        args.PushMarkup(Loc.GetString(vehicle.EngineRunning ? "pitbike-examine-running" : "pitbike-examine-stopped"));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<PitbikeComponent, PitbikeRunningComponent, PhysicsComponent, VehicleComponent>();
        while (query.MoveNext(out var uid, out var bike, out var running, out var physics, out var vehicle))
        {
            if (!vehicle.EngineRunning)
            {
                SetRunning((uid, bike), false);
                continue;
            }

            var speedSquared = physics.LinearVelocity.LengthSquared();
            var moving = speedSquared > 0.09f;
            if (running.Moving != moving)
            {
                running.Moving = moving;
                _ambient.SetAmbience(uid, moving);
                _appearance.SetData(uid, VehicleState.Animated, moving);
            }

            running.UntilPulse -= frameTime;
            if (running.UntilPulse > 0f)
                continue;
            running.UntilPulse += 1f;

            if (!_solutions.TryGetSolution(uid, Tank, out var tank, out var solution)
                || solution.GetTotalPrototypeQuantity(PitbikeIgnitionSystem.Fuel) < bike.Reserve + bike.FuelPerSecond)
            {
                SetRunning((uid, bike), false);
                continue;
            }

            _solutions.RemoveReagent(tank.Value, PitbikeIgnitionSystem.Fuel.Id, bike.FuelPerSecond);
            _atmos.AdjustTileMixture(uid, Gas.CarbonDioxide, bike.ExhaustMoles, excite: true);
            var xform = Transform(uid);
            // Directional RSI art is not perfectly symmetric. Anchor each puff at its painted silencer.
            var offset = xform.LocalRotation.GetCardinalDir() switch
            {
                Direction.East => new Vector2(-14f, -1f),
                Direction.West => new Vector2(10f, -7f),
                _ => new Vector2(5f, -4f),
            };
            SpawnAtPosition(bike.ExhaustEffect, xform.Coordinates.Offset(offset / 32f));

            if (solution.GetTotalPrototypeQuantity(PitbikeIgnitionSystem.Fuel) <= bike.Reserve)
                SetRunning((uid, bike), false);
        }

        UpdateOpenTanks(frameTime);
    }

    private void UpdateOpenTanks(float frameTime)
    {
        // Fuel also sloshes out of a fast, coasting bike after the key is removed.
        var openCaps = EntityQueryEnumerator<PitbikeComponent, PitbikeOpenFuelCapComponent, PhysicsComponent>();
        while (openCaps.MoveNext(out var uid, out var bike, out var cap, out var body))
        {
            cap.UntilSpill -= frameTime;
            if (cap.UntilSpill > 0f)
                continue;
            cap.UntilSpill += 1f;

            if (body.LinearVelocity.LengthSquared() < bike.SpillSpeed * bike.SpillSpeed
                || !_solutions.TryGetSolution(uid, Tank, out var tank, out var solution)
                || solution.Volume <= 0)
                continue;

            _puddles.TrySpillAt(uid, _solutions.SplitSolution(tank.Value, bike.SpillPerSecond), out _, sound: false);
            if (HasComp<PitbikeRunningComponent>(uid) && solution.GetTotalPrototypeQuantity(PitbikeIgnitionSystem.Fuel) <= bike.Reserve)
                SetRunning((uid, bike), false);
        }
    }
}
