using System.Linq;
using Content.Shared._Arcane.Mech;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mining;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Mech;

[RegisterComponent]
public sealed partial class MechMineralScannerComponent : Component
{
    [DataField]
    public float Range = 8;
}

[RegisterComponent]
public sealed partial class MechMineralScannerHostComponent : Component
{
    public bool HasPower;
}

public sealed partial class MechMineralScannerSystem : EntitySystem
{
    [Dependency] private MiningScannerSystem _scanner = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MechMineralScannerComponent, MechEquipmentInsertedEvent>(OnInstalled);
        SubscribeLocalEvent<MechMineralScannerHostComponent, EntInsertedIntoContainerMessage>(OnInserted);
        SubscribeLocalEvent<MechMineralScannerHostComponent, EntRemovedFromContainerMessage>(OnRemoved);
        SubscribeLocalEvent<MechMineralScannerHostComponent, MechEnergyChangedEvent>(OnEnergyChanged);
        SubscribeLocalEvent<MechPilotComponent, MiningScannerExternalRangeEvent>(OnGetRange);
    }

    private void OnInstalled(Entity<MechMineralScannerComponent> ent, ref MechEquipmentInsertedEvent args)
    {
        if (!TryComp<MechComponent>(args.Mech, out var mech) || !mech.EquipmentContainer.Contains(ent))
            return;

        EnsureComp<MechMineralScannerHostComponent>(args.Mech).HasPower = mech.Energy > 0;
        RefreshPilot(mech);
    }

    private void OnInserted(Entity<MechMineralScannerHostComponent> host, ref EntInsertedIntoContainerMessage args)
    {
        if (TryComp<MechComponent>(host, out var mech) && args.Container == mech.PilotSlot)
            _scanner.UpdateViewerComponent(args.Entity);
    }

    private void OnRemoved(Entity<MechMineralScannerHostComponent> host, ref EntRemovedFromContainerMessage args)
    {
        if (!TryComp<MechComponent>(host, out var mech))
            return;

        if (args.Container == mech.PilotSlot)
        {
            if (!TerminatingOrDeleted(args.Entity))
                _scanner.UpdateViewerComponent(args.Entity);
            return;
        }

        if (args.Container != mech.EquipmentContainer)
            return;

        if (!mech.EquipmentContainer.ContainedEntities.Any(uid => HasComp<MechMineralScannerComponent>(uid)))
            RemComp<MechMineralScannerHostComponent>(host);

        RefreshPilot(mech);
    }

    private void OnEnergyChanged(Entity<MechMineralScannerHostComponent> host, ref MechEnergyChangedEvent args)
    {
        var hasPower = args.Energy > 0;
        if (host.Comp.HasPower == hasPower)
            return;

        host.Comp.HasPower = hasPower;
        if (TryComp<MechComponent>(host, out var mech))
            RefreshPilot(mech);
    }

    private void OnGetRange(Entity<MechPilotComponent> pilot, ref MiningScannerExternalRangeEvent args)
    {
        if (!HasComp<MechMineralScannerHostComponent>(pilot.Comp.Mech) ||
            !TryComp<MechComponent>(pilot.Comp.Mech, out var mech) || mech.Broken ||
            mech.Energy <= 0 || !mech.PilotSlot.Contains(pilot) || TerminatingOrDeleted(pilot.Comp.Mech))
            return;

        foreach (var id in mech.EquipmentContainer.ContainedEntities)
        {
            if (TryComp<MechMineralScannerComponent>(id, out var module) && !TerminatingOrDeleted(id))
                args.Include(module.Range);
        }
    }

    private void RefreshPilot(MechComponent mech)
    {
        if (mech.PilotSlot.ContainedEntity is { } pilot && !TerminatingOrDeleted(pilot))
            _scanner.UpdateViewerComponent(pilot);
    }
}
