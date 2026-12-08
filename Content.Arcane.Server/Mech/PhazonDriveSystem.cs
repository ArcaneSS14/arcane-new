using Content.Arcane.Shared.Mech;
using Content.Server.Mech.Systems;
using Content.Shared._Arcane.Mech;
using Content.Shared.Actions;
using Content.Shared.Damage.Systems;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Content.Trauma.Common.Interaction;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Mech;

[RegisterComponent]
public sealed partial class PhazonPilotComponent : Component;

public sealed partial class PhazonDriveSystem : EntitySystem
{
    [Dependency] private SharedPhazonCollisionSystem _collision = default!;
    [Dependency] private MechSystem _mechs = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _clock = default!;

    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        SubscribeLocalEvent<PhazonDriveComponent, EntInsertedIntoContainerMessage>(OnInsert);
        SubscribeLocalEvent<PhazonDriveComponent, EntRemovedFromContainerMessage>(OnRemove, after: [typeof(MechSystem)]);
        SubscribeLocalEvent<PhazonDriveComponent, PhazonPhaseActionEvent>(OnToggle);
        SubscribeLocalEvent<PhazonDriveComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<PhazonDriveComponent, UserInteractAttemptEvent>(OnInteract, before: [typeof(MechSystem)]);
        SubscribeLocalEvent<PhazonDriveComponent, MechEnergyChangedEvent>(OnEnergyChanged);
        SubscribeLocalEvent<PhazonDriveComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<PhazonDriveComponent, BoundUserInterfaceMessageAttempt>(OnUiAttempt);
        SubscribeLocalEvent<PhazonDriveComponent, MechEjectPilotEvent>(OnEjectAttempt, before: [typeof(SharedMechSystem)]);
        SubscribeLocalEvent<PhazonPilotComponent, AttemptMeleeEvent>(OnMelee);
        SubscribeLocalEvent<PhazonPilotComponent, MechPilotRelayedEvent<ShotAttemptedEvent>>(OnPilotShoot);
    }

    private void OnInsert(Entity<PhazonDriveComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!TryComp<MechComponent>(ent, out var mech) || args.Container != mech.PilotSlot)
            return;

        EnsureComp<PhazonPilotComponent>(args.Entity);
        _actions.AddAction(args.Entity, ref ent.Comp.Action, ent.Comp.ActionPrototype, ent.Owner);
    }

    private void OnRemove(Entity<PhazonDriveComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!TryComp<MechComponent>(ent, out var mech) || !TryComp<PhazonPhaseComponent>(ent, out var phase))
            return;

        if (args.Container != mech.PilotSlot)
            return;

        RemComp<PhazonPilotComponent>(args.Entity);
        Stop(ent, phase);
    }

    private void OnEnergyChanged(Entity<PhazonDriveComponent> ent, ref MechEnergyChangedEvent args)
    {
        if (args.Energy < ent.Comp.StepCost && TryComp<PhazonPhaseComponent>(ent, out var phase))
            Stop(ent, phase);
    }

    private void OnToggle(Entity<PhazonDriveComponent> ent, ref PhazonPhaseActionEvent args)
    {
        if (args.Handled || !TryComp<MechComponent>(ent, out var mech) ||
            mech.PilotSlot.ContainedEntity != args.Performer ||
            !TryComp<PhazonPhaseComponent>(ent, out var phase))
            return;

        args.Handled = true;
        if (phase.Mode == PhazonPhaseMode.Active)
        {
            Stop(ent, phase);
            return;
        }

        if (phase.Mode != PhazonPhaseMode.Off || mech.Broken || mech.Integrity <= 0 ||
            mech.Energy < ent.Comp.StepCost || Transform(ent).GridUid == null)
            return;

        ent.Comp.ActiveSince = _clock.CurTime;
        _collision.SetMode((ent, phase), PhazonPhaseMode.Active);
        _actions.SetToggled(ent.Comp.Action, true);
    }

    private void OnInteract(Entity<PhazonDriveComponent> ent, ref UserInteractAttemptEvent args)
    {
        if (TryComp<PhazonPhaseComponent>(ent, out var phase) && phase.Mode != PhazonPhaseMode.Off)
            args.Handled = true;
    }

    private bool IsPhased(EntityUid chassis)
        => TryComp<PhazonPhaseComponent>(chassis, out var phase) && phase.Mode != PhazonPhaseMode.Off;

    private bool IsPilotPhased(EntityUid pilot)
        => TryComp<MechPilotComponent>(pilot, out var rider) && IsPhased(rider.Mech);

    private void OnShoot(Entity<PhazonDriveComponent> ent, ref ShotAttemptedEvent args)
    {
        if (IsPhased(ent))
            args.Cancel();
    }

    private void OnPilotShoot(Entity<PhazonPilotComponent> ent, ref MechPilotRelayedEvent<ShotAttemptedEvent> args)
    {
        if (IsPilotPhased(ent))
            args.Args.Cancel();
    }

    private void OnMelee(Entity<PhazonPilotComponent> ent, ref AttemptMeleeEvent args)
    {
        if (IsPilotPhased(ent))
            args.Cancelled = true;
    }

    private void OnUiAttempt(Entity<PhazonDriveComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (IsPhased(ent))
            args.Cancel();
    }

    private void OnEjectAttempt(Entity<PhazonDriveComponent> ent, ref MechEjectPilotEvent args)
    {
        if (args.Handled || !IsPhased(ent) || !_collision.OverlapsWall(ent))
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("arcane-phazon-eject-blocked"), ent, args.Performer);
    }

    private void OnMove(Entity<PhazonDriveComponent> ent, ref MoveEvent args)
    {
        if (!TryComp<PhazonPhaseComponent>(ent, out var phase))
            return;

        if (phase.Mode == PhazonPhaseMode.Egress)
        {
            if (!_collision.OverlapsWall(ent))
                _collision.SetMode((ent, phase), PhazonPhaseMode.Off);
            return;
        }

        if (phase.Mode != PhazonPhaseMode.Active || args.OnlyRotation)
            return;

        var grid = args.Component.GridUid;
        if (args.ParentChanged || !TryComp<MapGridComponent>(grid, out var gridComp))
        {
            Stop(ent, phase);
            return;
        }

        var oldTile = _map.TileIndicesFor(grid.Value, gridComp, args.OldPosition);
        var newTile = _map.TileIndicesFor(grid.Value, gridComp, args.NewPosition);
        if (oldTile != newTile && !_mechs.TryChangeEnergy(ent, -ent.Comp.StepCost))
            Stop(ent, phase);
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<PhazonDriveComponent, PhazonPhaseComponent, MechComponent>();
        var now = _clock.CurTime;
        while (query.MoveNext(out var uid, out var drive, out var phase, out var mech))
        {
            if (phase.Mode == PhazonPhaseMode.Off)
                continue;

            if (mech.Broken || mech.Integrity <= 0)
            {
                _collision.SetMode((uid, phase), PhazonPhaseMode.Off);
                _actions.SetToggled(drive.Action, false);
                continue;
            }

            if (phase.Mode == PhazonPhaseMode.Egress)
            {
                if (now < drive.DamageAt)
                    continue;

                if (!_collision.OverlapsWall(uid))
                    _collision.SetMode((uid, phase), PhazonPhaseMode.Off);
                else
                {
                    drive.DamageAt = now + OneSecond;
                    Hurt(uid, drive);
                }
                continue;
            }

            var elapsed = drive.UsedTime + (now - drive.ActiveSince);
            if (elapsed < OneSecond)
                continue;

            // Keep the partial active second across toggles. Toggle spam cannot reset upkeep.
            drive.UsedTime = elapsed - OneSecond;
            drive.ActiveSince = now;
            if (!_mechs.TryChangeEnergy(uid, -drive.UpkeepCost, mech))
                Stop((uid, drive), phase);
        }
    }

    private void Stop(Entity<PhazonDriveComponent> ent, PhazonPhaseComponent phase)
    {
        if (phase.Mode != PhazonPhaseMode.Active || TerminatingOrDeleted(ent))
            return;

        ent.Comp.UsedTime += _clock.CurTime - ent.Comp.ActiveSince;
        _actions.SetToggled(ent.Comp.Action, false);
        if (!_collision.OverlapsWall(ent))
        {
            _collision.SetMode((ent, phase), PhazonPhaseMode.Off);
            return;
        }

        _collision.SetMode((ent, phase), PhazonPhaseMode.Egress);
        ent.Comp.DamageAt = _clock.CurTime + OneSecond;
        Hurt(ent, ent.Comp);
    }

    private void Hurt(EntityUid mech, PhazonDriveComponent drive)
        => _damage.TryChangeDamage(mech, drive.EgressDamage, ignoreResistances: true);
}
