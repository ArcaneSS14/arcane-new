using Content.Arcane.Shared.Mech;
using Content.Server.Mining;
using Content.Shared._Arcane.Mech;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Interaction;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Robust.Shared.Containers;

namespace Content.Arcane.Server.Mech;

[RegisterComponent]
public sealed partial class ClarkeOreHoldComponent : Component
{
    public const string BoxSlot = "clarke-ore-hold";
    public EntityUid? OpenAction;
    public EntityUid? DumpAction;
}

[RegisterComponent]
public sealed partial class ClarkeOreBoxComponent : Component;

public sealed partial class ClarkeOreHoldSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<TagPrototype> Pickaxe = "Pickaxe";
    private static readonly EntProtoId Box = "ArcaneClarkeOreBox";
    private static readonly EntProtoId OpenAction = "ArcaneActionClarkeOpenOreHold";
    private static readonly EntProtoId DumpAction = "ArcaneActionClarkeDumpOreHold";

    public override void Initialize()
    {
        SubscribeLocalEvent<ClarkeOreHoldComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ClarkeOreHoldComponent, EntInsertedIntoContainerMessage>(OnPilotEntered);
        SubscribeLocalEvent<ClarkeOreHoldComponent, EntRemovedFromContainerMessage>(OnPilotLeft);
        SubscribeLocalEvent<ClarkeOreHoldComponent, ClarkeOpenOreHoldEvent>(OnOpen);
        SubscribeLocalEvent<ClarkeOreHoldComponent, ClarkeDumpOreHoldEvent>(OnDump);
        SubscribeLocalEvent<ClarkeOreHoldComponent, UserActivateInWorldEvent>(OnLoad);
        SubscribeLocalEvent<ClarkeOreHoldComponent, MechBrokenEvent>(OnBroken);
        SubscribeLocalEvent<ClarkeOreHoldComponent, EntityTerminatingEvent>(OnHostTerminating);
        SubscribeLocalEvent<ClarkeOreBoxComponent, AccessibleOverrideEvent>(OnBoxAccess);
        SubscribeLocalEvent<ClarkeOreBoxComponent, BoundUserInterfaceMessageAttempt>(OnBoxUiAttempt);
        SubscribeLocalEvent<ClarkeOreBoxComponent, EntityTerminatingEvent>(OnBoxTerminating);
        SubscribeLocalEvent<MechEquipmentComponent, MinedOreDropEvent>(OnMinedOreDrop);
    }

    private void OnMapInit(Entity<ClarkeOreHoldComponent> ent, ref MapInitEvent args)
    {
        var slot = _containers.EnsureContainer<ContainerSlot>(ent, ClarkeOreHoldComponent.BoxSlot);
        if (slot.ContainedEntity == null)
            TrySpawnInContainer(Box, ent, slot.ID, out _);
    }

    private void OnPilotEntered(Entity<ClarkeOreHoldComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (!TryComp<MechComponent>(ent, out var mech) || args.Container != mech.PilotSlot)
            return;

        _actions.AddAction(args.Entity, ref ent.Comp.OpenAction, OpenAction, ent.Owner);
        _actions.AddAction(args.Entity, ref ent.Comp.DumpAction, DumpAction, ent.Owner);
    }

    private void OnPilotLeft(Entity<ClarkeOreHoldComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (TryComp<MechComponent>(ent, out var mech) && args.Container == mech.PilotSlot &&
            TryGetBox(ent, out var box) && !TerminatingOrDeleted(box))
            _ui.CloseUi(box.Owner, StorageComponent.StorageUiKey.Key, args.Entity);
    }

    private bool TryGetBox(EntityUid host, out Entity<StorageComponent> box)
    {
        box = default;
        if (!_containers.TryGetContainer(host, ClarkeOreHoldComponent.BoxSlot, out var slot) ||
            slot is not ContainerSlot { ContainedEntity: { } uid } ||
            !HasComp<ClarkeOreBoxComponent>(uid) ||
            !TryComp<StorageComponent>(uid, out var storage))
            return false;

        box = (uid, storage);
        return true;
    }

    private bool IsPilot(EntityUid host, EntityUid actor)
        => !TerminatingOrDeleted(host) && TryComp<MechComponent>(host, out var mech) &&
           !mech.Broken && mech.PilotSlot?.ContainedEntity == actor;

    private bool CanAccessBox(EntityUid box, EntityUid actor)
        => _containers.TryGetContainingContainer(box, out var slot) &&
           slot.ID == ClarkeOreHoldComponent.BoxSlot && HasComp<ClarkeOreHoldComponent>(slot.Owner) && IsPilot(slot.Owner, actor);

    private void OnBoxAccess(Entity<ClarkeOreBoxComponent> ent, ref AccessibleOverrideEvent args)
    {
        if (args.Target != ent.Owner || args.Handled && !args.Accessible)
            return;

        args.Handled = true;
        args.Accessible = CanAccessBox(ent, args.User);
    }

    private void OnBoxUiAttempt(Entity<ClarkeOreBoxComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.UiKey is StorageComponent.StorageUiKey.Key && !CanAccessBox(ent, args.Actor))
            args.Cancel();
    }

    private void OnOpen(EntityUid ent, ClarkeOreHoldComponent component, ClarkeOpenOreHoldEvent args)
    {
        if (args.Handled || !IsPilot(ent, args.Performer) ||
            !TryGetBox(ent, out var box) || TerminatingOrDeleted(box))
            return;

        if (_ui.IsUiOpen(box.Owner, StorageComponent.StorageUiKey.Key, args.Performer))
            _ui.CloseUi(box.Owner, StorageComponent.StorageUiKey.Key, args.Performer);
        else
            _storage.OpenStorageUI(box, args.Performer, box.Comp, silent: false);

        args.Handled = true;
    }

    private void OnDump(EntityUid ent, ClarkeOreHoldComponent component, ClarkeDumpOreHoldEvent args)
    {
        if (args.Handled || !IsPilot(ent, args.Performer) ||
            !TryGetBox(ent, out var box) || TerminatingOrDeleted(box))
            return;

        Spill(box, ent);
        args.Handled = true;
    }

    private void OnLoad(EntityUid ent, ClarkeOreHoldComponent component, UserActivateInWorldEvent args)
    {
        if (args.Handled || args.User != ent || !TryComp<MechComponent>(ent, out var mech) ||
            mech.CurrentSelectedEquipment != null || mech.PilotSlot?.ContainedEntity is not { } pilot ||
            !IsPilot(ent, pilot) || !_blocker.CanConsciouslyPerformAction(pilot) ||
            !TryGetBox(ent, out var box) || TerminatingOrDeleted(box) ||
            TerminatingOrDeleted(args.Target) || Transform(args.Target).Anchored ||
            _containers.IsEntityInContainer(args.Target) ||
            !_interaction.InRangeUnobstructed(ent, args.Target))
            return;

        if (!_storage.CanInsert(box, args.Target, out var reason, box.Comp))
        {
            if (reason == "comp-storage-insufficient-capacity")
                _popup.PopupEntity(Loc.GetString(reason), ent, pilot);
            return;
        }

        args.Handled = _storage.Insert(box, args.Target, out _, pilot, box.Comp);
    }

    private void OnMinedOreDrop(Entity<MechEquipmentComponent> tool, ref MinedOreDropEvent args)
    {
        if (tool.Comp.EquipmentOwner is not { } host || !HasComp<ClarkeOreHoldComponent>(host) ||
            !TryComp<MechComponent>(host, out var mech) || mech.CurrentSelectedEquipment != tool.Owner ||
            !mech.EquipmentContainer.Contains(tool.Owner) || !IsPilot(host, args.Miner) ||
            !_tags.HasTag(tool.Owner, Pickaxe) || !TryGetBox(host, out var box) || TerminatingOrDeleted(box) ||
            !_storage.CanInsert(box, args.Ore, out _, box.Comp))
            return;

        _storage.Insert(box, args.Ore, out _, args.Miner, box.Comp, playSound: false, playVisual: false);
    }

    private void OnBroken(Entity<ClarkeOreHoldComponent> ent, ref MechBrokenEvent args)
    {
        if (TryGetBox(ent, out var box))
            Spill(box, ent);
    }

    private void OnHostTerminating(Entity<ClarkeOreHoldComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TryGetBox(ent, out var box))
            Spill(box, ent);
    }

    private void OnBoxTerminating(Entity<ClarkeOreBoxComponent> ent, ref EntityTerminatingEvent args)
    {
        if (TryComp<StorageComponent>(ent, out var storage) &&
            _containers.TryGetContainingContainer(ent.Owner, out var slot) && slot.ID == ClarkeOreHoldComponent.BoxSlot)
            Spill((ent, storage), slot.Owner);
    }

    private void Spill(Entity<StorageComponent> box, EntityUid host)
    {
        if (box.Comp.Container.ContainedEntities.Count > 0)
            _containers.EmptyContainer(box.Comp.Container, force: true, destination: _transform.GetMoverCoordinates(host));
    }
}
