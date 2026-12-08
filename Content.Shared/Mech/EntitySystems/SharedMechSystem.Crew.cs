// Arcane-Start
using Content.Shared._Arcane.Mech;
using Content.Goobstation.Common.Mech;
using Content.Shared.Interaction.Components;
using Content.Shared.Mech.Components;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Containers;

namespace Content.Shared.Mech.EntitySystems;

public abstract partial class SharedMechSystem
{
    [Dependency] private SharedUserInterfaceSystem _crewUi = default!;
    private void InitializeMechCrew()
    {
        SubscribeLocalEvent<MechCrewComponent, ComponentStartup>(OnCrewStartup);
        SubscribeLocalEvent<MechCrewComponent, MechChangeSeatEvent>(OnChangeSeat);
        SubscribeLocalEvent<MechCrewComponent, EntInsertedIntoContainerMessage>(OnCrewInserted);
        SubscribeLocalEvent<MechCrewComponent, EntRemovedFromContainerMessage>(OnCrewRemoved);
    }

    private void OnCrewStartup(Entity<MechCrewComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.GunnerSlot = _container.EnsureContainer<ContainerSlot>(ent, MechCrewComponent.GunnerSlotId);
    }

    /// <summary>For a single-seat mech the driver also controls equipment.</summary>
    public EntityUid? GetEquipmentOperator(Entity<MechComponent> mech)
    {
        if (!TryComp<MechCrewComponent>(mech, out var crew))
            return mech.Comp.PilotSlot?.ContainedEntity;

        return crew.EquipmentSuspended ? null : crew.GunnerSlot?.ContainedEntity;
    }

    public EntityUid? GetFirstOccupant(Entity<MechComponent> mech)
        => mech.Comp.PilotSlot?.ContainedEntity ??
            (TryComp<MechCrewComponent>(mech, out var crew) ? crew.EquipmentSuspended ? null : crew.GunnerSlot?.ContainedEntity : null);

    public bool IsCrewMember(Entity<MechComponent> mech, EntityUid user)
        => user == mech.Comp.PilotSlot?.ContainedEntity ||
            TryComp<MechCrewComponent>(mech, out var crew) && user == crew.GunnerSlot?.ContainedEntity;

    private ContainerSlot? GetNextCrewSeat(MechComponent mech, MechCrewComponent crew)
        => mech.PilotSlot.ContainedEntity == null
            ? mech.PilotSlot
            : crew.GunnerSlot is { ContainedEntity: null } gunner ? gunner : null;

    private bool CanEnterCrewSeat(Entity<MechComponent> mech, MechCrewComponent crew, EntityUid passenger)
        => !mech.Comp.Broken && !HasComp<MechPilotComponent>(passenger) &&
            GetNextCrewSeat(mech.Comp, crew) != null && _actionBlocker.CanMove(passenger);

    private bool TryEnterCrewSeat(Entity<MechComponent> mech, MechCrewComponent crew, EntityUid passenger)
        => CanEnterCrewSeat(mech, crew, passenger) && GetNextCrewSeat(mech.Comp, crew) is { } seat &&
            _container.Insert(passenger, seat);

    private bool TryExitCrewSeat(Entity<MechComponent> mech, MechCrewComponent crew, EntityUid passenger, bool force = false)
    {
        if (!passenger.IsValid())
        {
            if (GetFirstOccupant(mech) is not { } occupant)
                return false;

            passenger = occupant;
        }

        if (mech.Comp.PilotSlot.Contains(passenger))
            return _container.Remove(passenger, mech.Comp.PilotSlot, force: force);

        return crew.GunnerSlot is { } gunner && gunner.Contains(passenger) && _container.Remove(passenger, gunner, force: force);
    }

    private void OnChangeSeat(Entity<MechCrewComponent> ent, ref MechChangeSeatEvent args)
    {
        if (!_net.IsServer || args.Handled || !TryComp<MechComponent>(ent, out var mech) ||
            mech.Broken || !_actionBlocker.CanConsciouslyPerformAction(args.Performer) ||
            ent.Comp.GunnerSlot is not { } gunner)
            return;

        ContainerSlot destination;
        if (mech.PilotSlot.Contains(args.Performer))
            destination = gunner;
        else if (gunner.Contains(args.Performer))
            destination = mech.PilotSlot;
        else
            return;

        if (destination.ContainedEntity == null)
            args.Handled = _container.Insert(args.Performer, destination);
    }

    private void OnCrewInserted(Entity<MechCrewComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!_net.IsServer || !TryComp<MechComponent>(ent, out var mech))
            return;

        var driver = args.Container == mech.PilotSlot;
        if (!driver && args.Container != ent.Comp.GunnerSlot)
            return;

        var passenger = args.Entity;
        var role = EnsureComp<MechPilotComponent>(passenger);
        role.Mech = ent.Owner;
        Dirty(passenger, role);

        if (driver)
        {
            CopyTileMovement(ent, passenger);
            _mover.SetRelay(passenger, ent);
            _actions.AddAction(passenger, ref mech.MechEjectActionEntity, mech.MechEjectAction, ent);
            _actions.AddAction(passenger, ref mech.ToggleActionEntity, mech.ToggleAction, ent);
            _actions.AddAction(passenger, ref ent.Comp.DriverSeatAction, ent.Comp.ChangeSeatAction, ent);
        }
        else
        {
            var interactions = EnsureComp<InteractionRelayComponent>(passenger);
            _interaction.SetRelay(passenger, ent, interactions);
            _actions.AddAction(passenger, ref ent.Comp.GunnerEjectAction, mech.MechEjectAction, ent);
            _actions.AddAction(passenger, ref mech.MechCycleActionEntity, mech.MechCycleAction, ent);
            _actions.AddAction(passenger, ref mech.MechUiActionEntity, mech.MechUiAction, ent);
            _actions.AddAction(passenger, ref ent.Comp.GunnerSeatAction, ent.Comp.ChangeSeatAction, ent);
        }

        _actionBlocker.UpdateCanMove(ent);
        UpdateAppearance(ent, mech);
        BlockHands(passenger, ent);
        var entered = new MechInsertedEvent(ent);
        RaiseLocalEvent(passenger, entered);
    }

    private void OnCrewRemoved(Entity<MechCrewComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!_net.IsServer || !TryComp<MechComponent>(ent, out var mech))
            return;

        var driver = args.Container == mech.PilotSlot;
        if (!driver && args.Container != ent.Comp.GunnerSlot)
            return;

        var passenger = args.Entity;
        if (driver)
        {
            ResetTileMovement(ent);
            RemComp<RelayInputMoverComponent>(passenger);
        }
        else
        {
            _crewUi.CloseUi(ent.Owner, MechUiKey.Key, passenger);
            RemComp<InteractionRelayComponent>(passenger);
        }

        RemComp<MechPilotComponent>(passenger);
        _actions.RemoveProvidedActions(passenger, ent);
        FreeHands(passenger, ent);
        if (TerminatingOrDeleted(ent))
            return;

        _actionBlocker.UpdateCanMove(ent);
        UpdateAppearance(ent, mech);
        var exited = new MechEjectedEvent(ent);
        RaiseLocalEvent(passenger, exited);
    }

    private void UpdateCrewAppearance(Entity<MechComponent> mech, AppearanceComponent appearance)
    {
        if (!TryComp<MechCrewComponent>(mech, out var crew))
            return;

        var status = MechCrewOccupancy.Empty;
        if (mech.Comp.PilotSlot?.ContainedEntity != null)
            status |= MechCrewOccupancy.Driver;
        if (crew.GunnerSlot?.ContainedEntity != null)
            status |= MechCrewOccupancy.Gunner;

        _appearance.SetData(mech, MechVisuals.CrewOccupancy, status, appearance);
    }
}
// Arcane-End
