using Content.Arcane.Shared.Mech;
using Content.Server.Mech.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;

namespace Content.Arcane.Server.Mech;

public sealed partial class MechIonThrusterSystem : EntitySystem
{
    [Dependency] private SharedMechIonThrusterSystem _thrusters = default!;
    [Dependency] private MechSystem _mechs = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MechComponent, MoveEvent>(OnMove);
        SubscribeLocalEvent<MechIonThrusterComponent, MechEquipmentUiStateReadyEvent>(OnState);
        SubscribeLocalEvent<MechIonThrusterComponent, MechEquipmentUiMessageRelayEvent>(OnMessage);
    }

    private void OnMove(Entity<MechComponent> mech, ref MoveEvent args)
    {
        if (args.OnlyRotation || !TryComp<InputMoverComponent>(mech, out var mover) ||
            !mover.CanMove || !mover.HasDirectionalMovement ||
            _thrusters.GetDrive(mech) is not { } drive ||
            !args.OldPosition.TryDistance(EntityManager, args.NewPosition, out var distance))
            return;

        // Count only driven movement, not inertial coasting. Preserve fractions across input changes.
        var total = drive.Comp.PoweredDistance + distance;
        var tiles = (int) total;
        drive.Comp.PoweredDistance = total - tiles;
        if (tiles <= 0)
            return;

        var charge = drive.Comp.EnergyPerTile * tiles;
        if (charge > mech.Comp.Energy)
            charge = mech.Comp.Energy;
        _mechs.TryChangeEnergy(mech, -charge, mech.Comp);
    }

    private void OnState(Entity<MechIonThrusterComponent> ent, ref MechEquipmentUiStateReadyEvent args)
        => args.States.Add(GetNetEntity(ent), new MechIonThrusterUiState(ent.Comp.Enabled));

    private void OnMessage(Entity<MechIonThrusterComponent> ent, ref MechEquipmentUiMessageRelayEvent args)
    {
        if (args.Message is not MechIonThrusterToggleMessage message ||
            !TryComp<MechEquipmentComponent>(ent, out var equipment) || equipment.EquipmentOwner is not { } owner ||
            TerminatingOrDeleted(owner) || !TryComp<MechComponent>(owner, out var mech) ||
            mech.Broken || mech.Integrity <= 0 || !mech.EquipmentContainer.Contains(ent) ||
            mech.PilotSlot.ContainedEntity != message.Actor || !_mobs.IsAlive(message.Actor) ||
            !_actionBlocker.CanComplexInteract(message.Actor))
            return;

        ent.Comp.Enabled = !ent.Comp.Enabled;
        Dirty(ent);
        _mechs.UpdateUserInterface(owner, mech);
    }
}
