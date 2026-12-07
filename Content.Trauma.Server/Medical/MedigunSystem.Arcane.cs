// Arcane-Start
using Content.Server.Interaction;
using Content.Server.Mech.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Trauma.Common.Interaction;
using Content.Trauma.Shared.Medical.Medigun.Components;
using Content.Trauma.Shared.Physics.ComplexJoint;
using Robust.Shared.Containers;

namespace Content.Trauma.Server.Medical;

[RegisterComponent]
public sealed partial class MountedMediGunComponent : Component;

[RegisterComponent]
public sealed partial class MountedMediGunHostComponent : Component;

public sealed partial class MountedMediGunInstallationSystem : EntitySystem
{
    [SubscribeLocalEvent(before: [typeof(MechEquipmentSystem)])]
    private void OnMountedInstallAttempt(Entity<MountedMediGunComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Target is { } target && HasComp<MechComponent>(target) && !HasComp<MountedMediGunHostComponent>(target))
            args.Handled = true;
    }

    [SubscribeLocalEvent(before: [typeof(MechEquipmentSystem)])]
    private void OnMountedInstallComplete(Entity<MountedMediGunComponent> ent, ref InsertEquipmentEvent args)
    {
        if (args.Args.Target is { } target && !HasComp<MountedMediGunHostComponent>(target))
            args.Handled = true;
    }
}

public sealed partial class MedigunSystem
{
    [Dependency] private ActionBlockerSystem _mountedActionBlocker = default!;
    [Dependency] private InteractionSystem _mountedInteraction = default!;
    [Dependency] private MechSystem _mountedMechs = default!;
    [Dependency] private MobStateSystem _mountedMobs = default!;
    [Dependency] private SharedContainerSystem _mountedContainers = default!;

    [SubscribeLocalEvent]
    private void OnMountedActivate(Entity<MountedMediGunHostComponent> ent, ref UserInteractAttemptEvent args)
    {
        if (args.Handled || args.Target is not { } target ||
            !TryComp<MechComponent>(ent, out var component) ||
            component.CurrentSelectedEquipment is not { } beam ||
            !HasComp<MountedMediGunComponent>(beam) || !TryComp<MediGunComponent>(beam, out var gun) ||
            !TryGetMountedHost(beam, gun, ent, out var mech))
            return;

        if (gun.HealedEntities.Contains(target))
        {
            StopMountedBeam((beam, gun));
            args.Handled = true;
            return;
        }

        if (_useDelay.IsDelayed(beam) || !CanLinkMountedPatient(mech, target, gun) ||
            HasComp<MediGunHealedComponent>(target))
            return;

        StopMountedBeam((beam, gun));
        args.Handled = TryConnect((beam, gun), mech, target, mounted: true, toggleUser: mech.Comp.PilotSlot.ContainedEntity);
    }

    [SubscribeLocalEvent]
    private void OnMountedPilotRemoved(Entity<MountedMediGunHostComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (!TryComp<MechComponent>(ent, out var mech) || args.Container != mech.PilotSlot)
            return;

        // Selection can change before the next beam update. Disconnect every beam linked to this chassis.
        foreach (var item in mech.EquipmentContainer.ContainedEntities)
        {
            if (HasComp<MountedMediGunComponent>(item) && TryComp<MediGunComponent>(item, out var gun) &&
                gun.ParentEntity == ent.Owner)
                StopMountedBeam((item, gun));
        }
    }

    [SubscribeLocalEvent]
    private void OnMountedRemoved(Entity<MountedMediGunComponent> ent, ref MechEquipmentRemovedEvent args)
    {
        if (TryComp<MediGunComponent>(ent, out var gun))
            StopMountedBeam((ent, gun));
    }

    [SubscribeLocalEvent]
    private void OnMountedTerminating(Entity<MountedMediGunComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TryComp<MediGunComponent>(ent, out var gun))
            StopMountedBeam((ent, gun));
    }

    private bool TryGetMountedHost(EntityUid item, MediGunComponent gun, EntityUid candidate, out Entity<MechComponent> mech)
    {
        mech = default;
        if (!TryComp<MechEquipmentComponent>(item, out var equipment) ||
            equipment.EquipmentOwner != candidate || TerminatingOrDeleted(candidate) ||
            !HasComp<MountedMediGunHostComponent>(candidate) ||
            !TryComp<MechComponent>(candidate, out var component) ||
            !component.EquipmentContainer.Contains(item) || component.CurrentSelectedEquipment != item ||
            component.Broken || component.Integrity <= 0 ||
            gun.BatteryWithdraw <= 0 || component.Energy < FixedPoint2.New(gun.BatteryWithdraw) ||
            component.PilotSlot.ContainedEntity is not { } pilot || !_mountedMobs.IsAlive(pilot) ||
            !_mountedActionBlocker.CanComplexInteract(pilot))
            return false;

        mech = (candidate, component);
        return true;
    }

    private bool CanLinkMountedPatient(Entity<MechComponent> mech, EntityUid target, MediGunComponent gun)
        => target != mech.Owner && !TerminatingOrDeleted(target) &&
           !_mountedContainers.IsEntityInContainer(target) && !_mountedMobs.IsDead(target) &&
           _whitelist.IsWhitelistPass(gun.HealAbleWhitelist, target) &&
           _mountedInteraction.InRangeUnobstructed(mech.Owner, target, gun.MaxRange, CollisionGroup.Opaque,
               overlapCheck: false);

    private void UpdateMountedBeam(Entity<MediGunComponent> ent, ref ComplexJointUpdateEvent args)
    {
        var gun = ent.Comp;
        if (!gun.IsActive)
            return;

        if (gun.ParentEntity is not { } host ||
            !TryGetMountedHost(ent, gun, host, out var mech) ||
            gun.HealedEntities.Count != 1 ||
            !args.UpdatedIds.TryGetValue(gun.JointKey, out var linked) ||
            !linked.Contains(gun.HealedEntities[0]))
        {
            StopMountedBeam(ent);
            return;
        }

        var patient = gun.HealedEntities[0];
        if (!CanLinkMountedPatient(mech, patient, gun) ||
            !TryComp<MediGunHealedComponent>(patient, out var marker) || marker.Source != ent.Owner)
        {
            StopMountedBeam(ent);
            return;
        }

        var now = _timing.CurTime;
        if (now < gun.NextTick)
            return;

        if (!_mountedMechs.TryChangeEnergy(mech.Owner, -FixedPoint2.New(gun.BatteryWithdraw), mech.Comp) ||
            !MediGunHealingTick(ent, patient))
        {
            StopMountedBeam(ent);
            return;
        }

        gun.NextTick = now + TimeSpan.FromSeconds(gun.Frequency);
        Dirty(ent);
    }

    private void StopMountedBeam(Entity<MediGunComponent> ent)
    {
        var gun = ent.Comp;
        if (!gun.IsActive)
            return;

        gun.IsActive = false;
        gun.ParentEntity = null;

        foreach (var patient in gun.HealedEntities)
        {
            if (!TerminatingOrDeleted(patient) && TryComp<MediGunHealedComponent>(patient, out var marker) &&
                marker.Source == ent.Owner)
                RemComp(patient, marker);
        }
        gun.HealedEntities.Clear();

        if (TerminatingOrDeleted(ent))
            return;

        _joint.ClearBeamJoints(ent.Owner, gun.JointKey);
        _toggle.TryDeactivate(ent.Owner, predicted: false, showPopup: false, consciousAction: false);
        Dirty(ent);
    }
}
// Arcane-End
