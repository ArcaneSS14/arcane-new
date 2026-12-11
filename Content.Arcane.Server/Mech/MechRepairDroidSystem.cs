using System.Diagnostics.CodeAnalysis;
using Content.Arcane.Shared.Mech;
using Content.Server.Mech.Systems;
using Content.Shared.Actions;
using Content.Shared.Damage.Systems;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Arcane.Server.Mech;

public sealed partial class MechRepairDroidSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MechSystem _mechs = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MechRepairDroidComponent, ToggleMechRepairDroidEvent>(OnToggle);
        SubscribeLocalEvent<MechRepairDroidComponent, MechEquipmentInsertedEvent>(OnInstalled);
        SubscribeLocalEvent<MechRepairDroidComponent, MechEquipmentRemovedEvent>(OnUninstalled);
        SubscribeLocalEvent<MechRepairDroidComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MechRepairDroidHostComponent, EntInsertedIntoContainerMessage>(OnMechInserted);
        SubscribeLocalEvent<MechRepairDroidHostComponent, EntRemovedFromContainerMessage>(OnMechRemoved);
    }

    private void OnInstalled(Entity<MechRepairDroidComponent> droid, ref MechEquipmentInsertedEvent args)
    {
        if (!TryComp<MechComponent>(args.Mech, out var mech) || !mech.EquipmentContainer.Contains(droid))
            return;

        EnsureComp<MechRepairDroidHostComponent>(args.Mech);
        SetPilot(droid, mech.PilotSlot.ContainedEntity);
    }

    private void OnUninstalled(Entity<MechRepairDroidComponent> droid, ref MechEquipmentRemovedEvent args)
        => Reset(droid);

    private void OnShutdown(Entity<MechRepairDroidComponent> droid, ref ComponentShutdown args)
        => Reset(droid);

    private void OnMechInserted(Entity<MechRepairDroidHostComponent> host, ref EntInsertedIntoContainerMessage args)
    {
        if (!TryComp<MechComponent>(host, out var mech) || args.Container != mech.PilotSlot)
            return;

        foreach (var equipment in mech.EquipmentContainer.ContainedEntities)
        {
            if (TryComp<MechRepairDroidComponent>(equipment, out var droid))
                SetPilot((equipment, droid), args.Entity);
        }
    }

    private void OnMechRemoved(Entity<MechRepairDroidHostComponent> host, ref EntRemovedFromContainerMessage args)
    {
        if (!TryComp<MechComponent>(host, out var mech))
            return;

        if (args.Container == mech.EquipmentContainer && TryComp<MechRepairDroidComponent>(args.Entity, out var removed))
        {
            Reset((args.Entity, removed));
            return;
        }

        if (args.Container != mech.PilotSlot)
            return;

        foreach (var equipment in mech.EquipmentContainer.ContainedEntities)
        {
            if (TryComp<MechRepairDroidComponent>(equipment, out var droid))
                SetPilot((equipment, droid), null);
        }
    }

    private void OnToggle(Entity<MechRepairDroidComponent> droid, ref ToggleMechRepairDroidEvent args)
    {
        if (args.Handled || !TryGetMech(droid, out _, out var mech) || args.Performer != mech.PilotSlot.ContainedEntity)
            return;

        args.Handled = true;
        if (droid.Comp.NextRepair != null)
        {
            Stop(droid.Comp);
            return;
        }

        if (mech.Integrity >= mech.MaxIntegrity || mech.Energy < droid.Comp.EnergyPerTick)
            return;

        foreach (var equipment in mech.EquipmentContainer.ContainedEntities)
        {
            if (equipment != droid.Owner && TryComp<MechRepairDroidComponent>(equipment, out var other) && other.NextRepair != null)
                return;
        }

        droid.Comp.NextRepair = _timing.CurTime + droid.Comp.Interval;
        _actions.SetToggled(droid.Comp.Action, true);
    }

    public override void Update(float frameTime)
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<MechRepairDroidComponent>();
        while (query.MoveNext(out var uid, out var droid))
        {
            if (droid.NextRepair is not { } next || next > now)
                continue;

            if (!TryGetMech(uid, out var mechUid, out var mech) || mech.Integrity >= mech.MaxIntegrity
                || !_mechs.TryChangeEnergy(mechUid, -droid.EnergyPerTick, mech))
            {
                Stop(droid);
                continue;
            }

            // Heal the damage source so the mech's normal integrity and appearance updates run.
            _damage.HealEvenly(mechUid, -droid.RepairPerTick, origin: uid);
            if (mech.Integrity >= mech.MaxIntegrity)
                Stop(droid);
            else
                droid.NextRepair = now + droid.Interval;
        }
    }

    private bool TryGetMech(EntityUid droid, out EntityUid uid, [NotNullWhen(true)] out MechComponent? mech)
    {
        uid = default;
        mech = null;
        if (!TryComp<MechEquipmentComponent>(droid, out var equipment) || equipment.EquipmentOwner is not { } owner
            || TerminatingOrDeleted(owner) || !TryComp(owner, out mech) || mech.Broken
            || !mech.EquipmentContainer.Contains(droid))
            return false;

        uid = owner;
        return true;
    }

    private void Reset(Entity<MechRepairDroidComponent> droid)
    {
        Stop(droid.Comp);
        SetPilot(droid, null);
    }

    private void SetPilot(Entity<MechRepairDroidComponent> droid, EntityUid? pilot)
    {
        var comp = droid.Comp;
        if (pilot == comp.Pilot)
            return;

        if (comp.Pilot != null)
            _actions.RemoveAction(comp.Action);

        comp.Pilot = pilot;
        if (pilot is not { } next || TerminatingOrDeleted(next))
            return;

        _actions.AddAction(next, ref comp.Action, comp.ToggleAction, droid);
        _actions.SetToggled(comp.Action, comp.NextRepair != null);
    }

    private void Stop(MechRepairDroidComponent droid)
    {
        droid.NextRepair = null;
        _actions.SetToggled(droid.Action, false);
    }
}
