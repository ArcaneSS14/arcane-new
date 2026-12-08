using System.Numerics;
using Content.Arcane.Shared.Mech;
using Content.Shared._Arcane.Mech;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Mech;

public sealed partial class SavannahSkyfallSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedSavannahSkyfallSystem _flight = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MovementSpeedModifierSystem _speed = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly DamageSpecifier DirectImpact = new() { DamageDict = { ["Blunt"] = 80 } };
    private static readonly DamageSpecifier NearbyImpact = new() { DamageDict = { ["Blunt"] = 15 } };

    public override void Initialize()
    {
        SubscribeLocalEvent<SavannahSkyfallComponent, EntInsertedIntoContainerMessage>(OnDriverInserted);
        SubscribeLocalEvent<SavannahSkyfallComponent, EntRemovedFromContainerMessage>(OnDriverRemoved);
        SubscribeLocalEvent<SavannahSkyfallComponent, SavannahSkyfallActionEvent>(OnSkyfall);
        SubscribeLocalEvent<SavannahSkyfallComponent, MechEnergyChangedEvent>(OnEnergyChanged);
        SubscribeLocalEvent<SavannahSkyfallComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<SavannahSkyfallComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<SavannahSkyfallComponent, MechEjectPilotEvent>(OnEject, before: [typeof(SharedMechSystem)]);
        SubscribeLocalEvent<SavannahSkyfallComponent, MechChangeSeatEvent>(OnChangeSeat, before: [typeof(SharedMechSystem)]);
    }

    private void OnDriverInserted(Entity<SavannahSkyfallComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!TryComp<MechComponent>(ent, out var mech) || args.Container != mech.PilotSlot)
            return;

        _actions.AddAction(args.Entity, ref ent.Comp.Action, ent.Comp.ActionPrototype, ent.Owner);
        ShowCooldown(ent.Comp);
    }

    private void OnDriverRemoved(Entity<SavannahSkyfallComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!TryComp<MechComponent>(ent, out var mech) || args.Container != mech.PilotSlot || TerminatingOrDeleted(ent))
            return;

        Interrupt(ent);
    }

    private void OnSkyfall(Entity<SavannahSkyfallComponent> ent, ref SavannahSkyfallActionEvent args)
    {
        if (args.Handled || !TryComp<MechComponent>(ent, out var mech) ||
            mech.PilotSlot.ContainedEntity != args.Performer || mech.Broken || mech.Integrity <= 0 || mech.Energy <= 0 ||
            !_blocker.CanConsciouslyPerformAction(args.Performer))
            return;

        var skyfall = ent.Comp;
        if (skyfall.Charging)
        {
            Interrupt(ent);
            args.Handled = true;
            return;
        }

        var source = Transform(ent);
        if (skyfall.Airborne || _timing.CurTime < skyfall.ReadyAt || source.GridUid is not { } grid ||
            !_flight.CanLandAt(ent, source.Coordinates, grid))
            return;

        skyfall.Charging = true;
        skyfall.ChargeStartedAt = _timing.CurTime;
        skyfall.LaunchGrid = grid;
        skyfall.LastLanding = source.Coordinates;
        _actions.SetToggled(skyfall.Action, true);
        args.Handled = true;
    }

    private void OnShutdown(Entity<SavannahSkyfallComponent> ent, ref ComponentShutdown args)
        => Interrupt(ent);

    private void OnEnergyChanged(Entity<SavannahSkyfallComponent> ent, ref MechEnergyChangedEvent args)
    {
        if (args.Energy <= 0)
            Interrupt(ent);
    }

    private void OnMove(Entity<SavannahSkyfallComponent> ent, ref MoveEvent args)
    {
        if (args.OnlyRotation)
            return;

        if (ent.Comp.Charging)
        {
            Interrupt(ent);
            return;
        }

        if (!ent.Comp.Airborne || ent.Comp.LaunchGrid is not { } gridUid ||
            args.Component.GridUid != gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        if (!args.ParentChanged && _map.TileIndicesFor(gridUid, grid, args.OldPosition) ==
            _map.TileIndicesFor(gridUid, grid, args.NewPosition))
            return;

        if (_flight.CanLandAt(ent, args.NewPosition, gridUid))
            ent.Comp.LastLanding = args.NewPosition;
    }

    private void OnEject(Entity<SavannahSkyfallComponent> ent, ref MechEjectPilotEvent args)
    {
        if (ent.Comp.Airborne)
            args.Handled = true;
    }

    private void OnChangeSeat(Entity<SavannahSkyfallComponent> ent, ref MechChangeSeatEvent args)
    {
        if (ent.Comp.Airborne)
            args.Handled = true;
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<SavannahSkyfallComponent, MechComponent>();
        while (query.MoveNext(out var uid, out var skyfall, out var mech))
        {
            if (!skyfall.Charging && !skyfall.Airborne)
                continue;

            if (mech.Broken || mech.Integrity <= 0 || mech.Energy <= 0 ||
                mech.PilotSlot.ContainedEntity is not { } driver || !_blocker.CanConsciouslyPerformAction(driver))
            {
                Interrupt((uid, skyfall));
                continue;
            }

            if (skyfall.Airborne)
            {
                if (now >= skyfall.LandsAt)
                    Land((uid, skyfall), true);
                continue;
            }

            var elapsed = now - skyfall.ChargeStartedAt;
            if (elapsed < skyfall.ChargeTime)
            {
                if (!skyfall.PoseSet && elapsed >= skyfall.ChargeTime * 0.6)
                    SetPose((uid, skyfall), true);
                continue;
            }

            if (skyfall.LaunchGrid is not { } grid || !_flight.CanLandAt(uid, Transform(uid).Coordinates, grid))
            {
                Interrupt((uid, skyfall));
                continue;
            }

            skyfall.Charging = false;
            skyfall.ReadyAt = now + skyfall.Cooldown;
            skyfall.LandsAt = now + skyfall.FlightTime;
            SetPose((uid, skyfall), true);
            _flight.SetAirborne((uid, skyfall), true);
            SetEquipmentSuspended(uid, true);
            _speed.RefreshMovementModifiers(uid);
            ShowCooldown(skyfall);
        }
    }

    private void Interrupt(Entity<SavannahSkyfallComponent> ent)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (ent.Comp.Airborne)
        {
            Land(ent, false);
            return;
        }

        if (!ent.Comp.Charging)
            return;

        var elapsed = _timing.CurTime - ent.Comp.ChargeStartedAt;
        var stages = Math.Clamp((int) (elapsed.TotalSeconds / 2), 0, 5);
        ent.Comp.ReadyAt = _timing.CurTime + TimeSpan.FromSeconds(10 * stages);
        ent.Comp.Charging = false;
        ent.Comp.LaunchGrid = null;
        SetPose(ent, false);
        _actions.SetToggled(ent.Comp.Action, false);
        ShowCooldown(ent.Comp);
    }

    private void Land(Entity<SavannahSkyfallComponent> ent, bool impact)
    {
        var source = Transform(ent);
        var landing = source.Coordinates;
        if (ent.Comp.LaunchGrid is { } launch &&
            !_flight.CanLandAt(ent, landing, launch))
        {
            if (_flight.CanLandAt(ent, ent.Comp.LastLanding, launch))
                _transform.SetCoordinates(ent, ent.Comp.LastLanding);
            else if (TryFindLanding(ent, launch, out var alternate))
                _transform.SetCoordinates(ent, alternate);
            else
                impact = false;
        }

        ent.Comp.LaunchGrid = null;
        _flight.SetAirborne(ent, false);
        SetEquipmentSuspended(ent, false);
        _speed.RefreshMovementModifiers(ent.Owner);
        SetPose(ent, false);
        _actions.SetToggled(ent.Comp.Action, false);
        if (impact)
            ApplyImpact(ent);
    }

    private bool TryFindLanding(Entity<SavannahSkyfallComponent> ent, EntityUid launch, out EntityCoordinates result)
    {
        result = default;
        if (!TryComp<MapGridComponent>(launch, out var grid) || !ent.Comp.LastLanding.IsValid(EntityManager))
            return false;

        var center = _map.TileIndicesFor(launch, grid, ent.Comp.LastLanding);
        for (var radius = 1; radius <= 3; radius++)
        {
            for (var x = -radius; x <= radius; x++)
            {
                for (var y = -radius; y <= radius; y++)
                {
                    if (Math.Abs(x) + Math.Abs(y) != radius)
                        continue;

                    var candidate = _map.GridTileToLocal(launch, grid, center + new Vector2i(x, y));
                    if (!_flight.CanLandAt(ent, candidate, launch))
                        continue;

                    result = candidate;
                    return true;
                }
            }
        }

        return false;
    }

    private void ApplyImpact(EntityUid chassis)
    {
        var point = _transform.GetMapCoordinates(chassis);
        _popup.PopupEntity(Loc.GetString("arcane-savannah-skyfall-land"), chassis);
        foreach (var victim in _lookup.GetEntitiesInRange(point, 1.25f, LookupFlags.Dynamic))
        {
            if (victim == chassis || !HasComp<MobStateComponent>(victim) || _containers.IsEntityInContainer(victim))
                continue;

            var distance = Vector2.DistanceSquared(_transform.GetMapCoordinates(victim).Position, point.Position);
            _damage.TryChangeDamage(victim, distance < 0.25f ? DirectImpact : NearbyImpact);
            _stun.TryKnockdown(victim, TimeSpan.FromSeconds(2));
        }
    }

    private void SetPose(Entity<SavannahSkyfallComponent> ent, bool value)
    {
        if (ent.Comp.PoseSet == value)
            return;

        ent.Comp.PoseSet = value;
        _appearance.SetData(ent, MechVisuals.SkyfallPose, value);
    }

    private void SetEquipmentSuspended(EntityUid chassis, bool value)
    {
        if (!TryComp<MechCrewComponent>(chassis, out var crew))
            return;

        crew.EquipmentSuspended = value;
        Dirty(chassis, crew);
    }

    private void ShowCooldown(SavannahSkyfallComponent ent)
    {
        if (ent.ReadyAt > _timing.CurTime)
            _actions.SetCooldown(ent.Action, _timing.CurTime, ent.ReadyAt);
    }
}
