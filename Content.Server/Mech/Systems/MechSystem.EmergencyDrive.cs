// Arcane-Start
using Content.Server.Mech.Components;
using Content.Shared._Arcane.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Trauma.Common.Heretic;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server.Mech.Systems;

public sealed partial class MechSystem
{
    private static readonly TimeSpan EmergencyDriveDuration = TimeSpan.FromSeconds(15);
    private const float EmergencyDriveSpeed = 1f;

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MovementSpeedModifierSystem _moveSpeed = default!;

    private void InitializeEmergencyDrive()
    {
        SubscribeLocalEvent<MechComponent, EntRemovedFromContainerMessage>(OnMechBatteryRemoved);
        SubscribeLocalEvent<MechComponent, BeforeMovespeedModifierAppliedEvent>(OnMechEmergencySpeed);
        SubscribeLocalEvent<MechComponent, RefreshWeightlessModifiersEvent>(OnMechEmergencyWeightlessSpeed);
        SubscribeLocalEvent<MechPilotComponent, AttemptMeleeEvent>(OnMechMeleeAttempt);
        SubscribeLocalEvent<BatteryComponent, ChargeChangedEvent>(OnMechCellChargeChanged);
        SubscribeLocalEvent<BatteryComponent, BatteryStateChangedEvent>(OnMechCellStateChanged);
    }

    private void OnMechBatteryRemoved(Entity<MechComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container == ent.Comp.BatterySlot && !TerminatingOrDeleted(ent))
            SyncMechBattery(ent, ent.Comp);
    }

    private void OnMechCellChargeChanged(Entity<BatteryComponent> ent, ref ChargeChangedEvent args)
    {
        SyncInstalledCell(ent);
    }

    private void OnMechCellStateChanged(Entity<BatteryComponent> ent, ref BatteryStateChangedEvent args)
    {
        SyncInstalledCell(ent);
    }

    private void SyncInstalledCell(EntityUid battery)
    {
        if (_container.TryGetContainingContainer(battery, out var slot) &&
            TryComp<MechComponent>(slot.Owner, out var mech) &&
            slot == mech.BatterySlot)
            SyncMechBattery(slot.Owner, mech);
    }

    private void SyncMechBattery(EntityUid uid, MechComponent mech)
    {
        var hadPower = mech.Energy > 0;
        var oldEnergy = mech.Energy;
        var oldCapacity = mech.MaxEnergy;
        if (mech.BatterySlot.ContainedEntity is { } battery && TryComp<BatteryComponent>(battery, out var cell))
        {
            mech.Energy = _battery.GetCharge((battery, cell));
            mech.MaxEnergy = cell.MaxCharge;
        }
        else
        {
            mech.Energy = 0;
            mech.MaxEnergy = 0;
        }

        var hasPower = mech.Energy > 0;
        if (hadPower != hasPower)
        {
            if (hasPower)
                RemComp<MechEmergencyDriveComponent>(uid);
            else if (!mech.Broken && mech.Integrity > 0)
                EnsureComp<MechEmergencyDriveComponent>(uid).ExpiresAt = _timing.CurTime + EmergencyDriveDuration;

            _moveSpeed.RefreshMovementModifiers(uid);
            _actionBlocker.UpdateCanMove(uid);
        }

        if (oldEnergy != mech.Energy || oldCapacity != mech.MaxEnergy)
        {
            Dirty(uid, mech);
            UpdateUserInterface(uid, mech);
        }

        if (oldEnergy != mech.Energy)
        {
            var changed = new MechEnergyChangedEvent(mech.Energy);
            RaiseLocalEvent(uid, ref changed);
        }
    }

    private bool HasEmergencyDrive(EntityUid uid)
        => TryComp<MechEmergencyDriveComponent>(uid, out var drive) && _timing.CurTime < drive.ExpiresAt;

    private void OnMechEmergencySpeed(Entity<MechComponent> ent, ref BeforeMovespeedModifierAppliedEvent args)
    {
        if (!HasEmergencyDrive(ent) || !TryComp<MovementSpeedModifierComponent>(ent, out var move))
            return;

        if (move.BaseWalkSpeed <= 0f || move.BaseSprintSpeed <= 0f)
            return;

        var speed = MathF.Min(EmergencyDriveSpeed,
            MathF.Min(args.WalkModifier * move.BaseWalkSpeed, args.SprintModifier * move.BaseSprintSpeed));
        args.WalkModifier = speed / move.BaseWalkSpeed;
        args.SprintModifier = speed / move.BaseSprintSpeed;
    }

    private void OnMechEmergencyWeightlessSpeed(Entity<MechComponent> ent, ref RefreshWeightlessModifiersEvent args)
    {
        if (HasEmergencyDrive(ent))
            args.WalkOnlySpeedCap = MathF.Min(args.WalkOnlySpeedCap ?? EmergencyDriveSpeed, EmergencyDriveSpeed);
    }

    private void OnMechMeleeAttempt(Entity<MechPilotComponent> ent, ref AttemptMeleeEvent args)
    {
        if (TryComp<MechComponent>(ent.Comp.Mech, out var mech) && mech.Energy <= 0)
            args.Cancelled = true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<MechEmergencyDriveComponent>();
        while (query.MoveNext(out var uid, out var drive))
        {
            if (_timing.CurTime < drive.ExpiresAt)
                continue;

            RemComp<MechEmergencyDriveComponent>(uid);
            _moveSpeed.RefreshMovementModifiers(uid);
            _actionBlocker.UpdateCanMove(uid);
        }
    }
}
// Arcane-End
