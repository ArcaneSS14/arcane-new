using System.Linq;
using Content.Server.Clothing.Systems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Clothing.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Item;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Storage;
using Content.Trauma.Common.Clothing;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    private sealed record RemovedItem(string Slot, bool Hand, EntityUid Entity);

    /// <summary>
    /// Finds only the gear a swap would disturb. Keep portable hand names across a provider swap.
    /// </summary>
    private bool TryPrepareInventory(EntityUid target, List<Replacement> plan, out Dictionary<string, int> depths,
        out List<RemovedItem> removal)
    {
        depths = new(StringComparer.Ordinal);
        removal = new();
        var inventory = _entities.System<InventorySystem>();
        var hands = _entities.System<SharedHandsSystem>();
        var providers = _entities.System<ExtraHandsEquipmentSystem>();
        var containers = _entities.System<SharedContainerSystem>();
        if (!inventory.TryGetSlots(target, out var definitions))
            return false;

        var byName = definitions.ToDictionary(slot => slot.Name.Id, StringComparer.Ordinal);
        var planned = plan.Where(item => !item.Item.Hand && item.Slot != null)
            .ToDictionary(item => item.Item.Slot, StringComparer.Ordinal);
        var replacedHands = plan.Where(item => item.Item.Hand && !item.FloorOnly)
            .Select(item => item.Item.Slot).ToHashSet(StringComparer.Ordinal);
        var oldHands = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var slot in definitions)
        {
            var id = slot.Name.Id;
            var depth = 0;
            var affected = planned.ContainsKey(id);
            for (var parent = slot.DependsOn; parent != null && byName.TryGetValue(parent.Value.Id, out var prerequisite);
                 parent = prerequisite.DependsOn)
            {
                if (++depth >= definitions.Length)
                    return false;
                affected |= planned.ContainsKey(prerequisite.Name.Id);
            }
            depths.Add(id, depth);
            if (!inventory.TryGetSlotEntity(target, id, out var old))
                continue;

            if (affected)
            {
                if (IsProtected(old.Value) || !inventory.TryGetSlotContainer(target, id, out var container, out _) ||
                    !containers.CanRemove(old.Value, container))
                    return false;
                removal.Add(new RemovedItem(id, false, old.Value));
            }

            foreach (var (name, _) in providers.GetEquipmentHandDefinitions(old.Value))
            {
                var key = OutfitItemRules.EquipmentHandKey(id, name);
                if ((affected || replacedHands.Contains(key)) && providers.TryResolveEquipmentHand(target, id, name, out var live))
                    oldHands.Add(live, key);
            }
        }

        foreach (var item in plan)
        {
            if (item.Prototype.TryComp<VirtualItemComponent>(out _, _components) ||
                item.Prototype.TryComp<UnremoveableComponent>(out _, _components))
                return false;
            if (!item.Item.Hand || item.FloorOnly)
                continue;
            var id = item.Item.Slot;
            if (!OutfitItemRules.TryParseEquipmentHand(id, out var slot, out var name))
            {
                oldHands.TryAdd(id, id);
                continue;
            }

            // A client cannot invent an equipment hand and thereby obtain an arbitrary floor spawn.
            if (!byName.TryGetValue(slot, out var def) || !def.ShowInWindow)
                return false;
            if (planned.TryGetValue(slot, out var replacement))
            {
                var definitionsForItem = ExtraHandsEquipmentSystem.GetEquipmentHandDefinitions(replacement.Prototype, _components);
                var definedHand = definitionsForItem.FirstOrDefault(entry => entry.Key == name);
                if (definedHand.Key == null || item.FromEditor && !HandAllows(definedHand.Value, item.Prototype))
                    return false;
            }
            else if (!providers.TryResolveEquipmentHand(target, slot, name, out var live) ||
                     !hands.TryGetHand(target, live, out var hand) || item.FromEditor && !HandAllows(hand.Value, item.Prototype))
                return false;
        }

        foreach (var (live, key) in oldHands)
        {
            if (hands.GetHeldItem(target, live) is not { } old)
                continue;
            if (IsProtected(old) || !hands.CanDropHeld(target, live, checkActionBlocker: false))
                return false;
            removal.Add(new RemovedItem(key, true, old));
        }
        return true;

        bool HandAllows(Hand hand, EntityPrototype prototype)
        {
            var whitelists = _entities.System<EntityWhitelistSystem>();
            return !whitelists.IsWhitelistFail(hand.Whitelist, prototype) && !whitelists.IsWhitelistPass(hand.Blacklist, prototype);
        }
    }

    private EntityUid? AttachedOwner(EntityUid item)
    {
        if (_entities.TryGetComponent<AttachedClothingComponent>(item, out var attached))
            return attached.AttachedUid;
        return _entities.TryGetComponent<MultiAttachedClothingComponent>(item, out var multi) ? multi.AttachedUid : null;
    }

    private bool IsProtected(EntityUid entity) => _entities.HasComponent<VirtualItemComponent>(entity) ||
        _entities.HasComponent<UnremoveableComponent>(entity) || _entities.IsQueuedForDeletion(entity);

    /// <summary>
    /// Issues each final selection once. Only physical incompatibility is a floor placement.
    /// </summary>
    private bool ApplyReplacements(EntityUid target, EntityCoordinates floor, List<Replacement> plan, bool dropReplaced,
        out bool changed, out int onFloor, out Dictionary<string, EntityUid> issuedSlots)
    {
        changed = false;
        onFloor = 0;
        issuedSlots = new(StringComparer.Ordinal);
        var transform = _entities.System<SharedTransformSystem>();
        if (!TryPrepareInventory(target, plan, out var depths, out var removal))
            return false;

        var inventory = _entities.System<InventorySystem>();
        var hands = _entities.System<SharedHandsSystem>();
        var providers = _entities.System<ExtraHandsEquipmentSystem>();
        var containers = _entities.System<SharedContainerSystem>();
        var chameleons = _entities.System<ChameleonClothingSystem>();
        var spawned = new List<EntityUid>();
        var wanted = new Dictionary<(string Slot, bool Hand), EntityUid>();
        var automaticHands = new Dictionary<EntityUid, string>();
        var detached = new List<RemovedItem>();
        var restored = new List<RemovedItem>();
        var displaced = new List<EntityUid>();
        var originals = removal.ToDictionary(item => (item.Slot, item.Hand));

        foreach (var replacement in plan)
        {
            var item = replacement.Item;
            var entity = _entities.SpawnAtPosition(replacement.Prototype.ID, floor);
            spawned.Add(entity);
            if (item.Hand && !replacement.FromEditor)
                automaticHands.Add(entity, item.Slot);
            if (item.Disguise != null)
                chameleons.SetSelectedPrototype(entity, item.Disguise);
            if (!string.IsNullOrWhiteSpace(item.CustomName))
                chameleons.SetOutfitItemName(entity, item.CustomName.Trim());
            if (!item.Hand)
                issuedSlots.Add(item.Slot, entity);
            if (replacement.FloorOnly)
            {
                onFloor++;
                continue;
            }
            wanted.Add((item.Slot, item.Hand), entity);
        }

        if (_entities.IsQueuedForDeletion(target) || !_entities.EntityExists(target) ||
            !transform.TryGetMapOrGridCoordinates(target, out _))
        {
            foreach (var item in spawned)
                _entities.DeleteEntity(item);
            return false;
        }

        var ordered = removal.OrderByDescending(item => Depth((item.Slot, item.Hand))).ToArray();
        var staged = new HashSet<EntityUid>();
        var settled = new HashSet<(string Slot, bool Hand)>();
        foreach (var level in wanted.Keys.Concat(originals.Keys).Distinct().GroupBy(Depth).OrderBy(group => group.Key))
        {
            var pending = level.Where(wanted.ContainsKey).ToList();
            // Releasing a sibling slot can make another item fit. Retry only after actual progress;
            // finish this dependency depth before touching its children (equipment hands are last).
            var progress = true;
            while (progress && pending.Count != 0)
            {
                progress = false;
                for (var i = 0; i < pending.Count; i++)
                {
                    var key = pending[i];
                    var item = wanted[key];
                    if (TouchesDeployedAssembly(key) ||
                        !key.Hand && !inventory.CanEquipWithoutActor(target, item, key.Slot, out _, assumeEmpty: true) ||
                        key.Hand && !ResolveHand(key.Slot, out _))
                        continue;
                    if (!DetachBranch(key))
                    {
                        changed = !RollBack();
                        return false;
                    }
                    if (!CanEquip(item, key))
                        continue;
                    if (!Equip(item, key))
                    {
                        changed = !RollBack();
                        return false;
                    }
                    settled.Add(key);
                    if (originals.TryGetValue(key, out var old))
                        displaced.Add(old.Entity);
                    pending.RemoveAt(i--);
                    progress = true;
                }
            }
            onFloor += pending.Count;
            foreach (var key in level)
            {
                if (settled.Contains(key) || !originals.TryGetValue(key, out var old) || !staged.Contains(old.Entity))
                    continue;
                // A changed parent can retire a hand or prevent its old dependent from fitting.
                // Otherwise put back exactly the old UID, not another instance of its prototype.
                if (CanEquip(old.Entity, key))
                {
                    if (!Equip(old.Entity, key))
                    {
                        changed = !RollBack();
                        return false;
                    }
                    restored.Add(old);
                }
            }
        }

        // A provider can fail to equip, leaving a different set of real hands than its preview.
        // Retry automatic items only in unclaimed, *empty* hands. Explicit choices never move.
        if (automaticHands.Count != 0)
        {
            var reserved = new HashSet<string>(StringComparer.Ordinal);
            foreach (var replacement in plan.Where(item => item.Item.Hand && item.FromEditor))
            {
                if (ResolveHand(replacement.Item.Slot, out var manual))
                    reserved.Add(manual);
            }
            var free = hands.EnumerateHands(target).Where(id => !reserved.Contains(id) && hands.GetHeldItem(target, id) == null).ToList();
            foreach (var (item, preferred) in automaticHands)
            {
                if (settled.Contains((preferred, true)))
                    continue;
                var index = free.FindIndex(hand => hands.CanPickupToHand(target, item, hand, checkActionBlocker: false));
                if (index < 0)
                    continue;
                if (!hands.TryPickup(target, item, free[index], checkActionBlocker: false, animate: false))
                {
                    changed = !RollBack();
                    return false;
                }
                free.RemoveAt(index);
                onFloor--;
            }
        }

        foreach (var entity in displaced)
        {
            if (dropReplaced)
                continue;
            // Only empty player-facing storage and removable item slots. Attachment, MOD, action
            // and other implementation containers belong to the old shell; never disassemble them.
            if (_entities.TryGetComponent<StorageComponent>(entity, out var bag))
            {
                foreach (var child in bag.Container.ContainedEntities.ToArray())
                {
                    if (!IsProtected(child) && AttachedOwner(child) == null)
                        containers.Remove(child, bag.Container, destination: floor);
                }
            }
            if (_entities.TryGetComponent<ItemSlotsComponent>(entity, out var slots))
            {
                var itemSlots = _entities.System<ItemSlotsSystem>();
                foreach (var slot in slots.Slots.Values.ToArray())
                {
                    if (slot.Item is { } child && !IsProtected(child) && AttachedOwner(child) == null)
                        itemSlots.TryEject(entity, slot, null, out _);
                }
            }
            if (CanDiscardShell(entity))
                _entities.QueueDeleteEntity(entity);
        }
        changed = spawned.Count != 0;
        if (changed)
            _logs.Add(LogType.AdminCommands, LogImpact.Medium,
                $"Admin {Player.Name} issued {spawned.Count} items to {_entities.ToPrettyString(target)} ({onFloor} on floor), drop replaced: {dropReplaced}");
        return true;

        bool CanDiscardShell(EntityUid entity)
        {
            var children = _entities.GetComponent<TransformComponent>(entity).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                // A garment's own stain solution is part of the garment, even when stained.
                // Keep actual items, attachments, and anything with contents of its own.
                if (!_entities.TryGetComponent<SolutionComponent>(child, out var solution) ||
                    _entities.System<SharedSolutionContainerSystem>().GetSolutionOwner((child, solution)) != entity ||
                    _entities.HasComponent<ItemComponent>(child) || IsProtected(child) ||
                    _entities.GetComponent<TransformComponent>(child).ChildCount != 0)
                    return false;
            }
            return true;
        }

        int Depth((string Slot, bool Hand) key) => key.Hand ? depths.Count : depths[key.Slot];

        bool TouchesDeployedAssembly((string Slot, bool Hand) key)
        {
            // Inspect the live outfit: spawning or equipping another item may have just deployed a piece.
            // Neither half is loose gear, and a MOD can have ordinary clothing underneath it.
            if (ordered.Length == 0)
                return false;
            foreach (var piece in inventory.GetHandOrInventoryEntities(target))
            {
                if (AttachedOwner(piece) is { } owner &&
                    ordered.Any(old => (old.Entity == piece || old.Entity == owner) && DependsOn(old, key)))
                    return true;
            }
            return false;
        }

        bool DetachBranch((string Slot, bool Hand) key)
        {
            foreach (var old in ordered)
            {
                if (staged.Contains(old.Entity) || !DependsOn(old, key))
                    continue;
                if (IsProtected(old.Entity))
                    return false;
                var removed = old.Hand
                    ? ResolveHand(old.Slot, out var hand) && hands.GetHeldItem(target, hand) == old.Entity &&
                      hands.TryDrop(target, hand, checkActionBlocker: false, doDropInteraction: false) &&
                      hands.GetHeldItem(target, hand) != old.Entity
                    : inventory.TryGetSlotEntity(target, old.Slot, out var worn) && worn == old.Entity &&
                      inventory.TryUnequip(target, old.Slot, silent: true, force: true);
                if (!removed)
                    return false;
                detached.Add(old);
                staged.Add(old.Entity);
                transform.SetCoordinates(old.Entity, floor);
            }
            return true;
        }

        bool DependsOn(RemovedItem old, (string Slot, bool Hand) key)
        {
            if (key.Hand)
                return old.Hand && old.Slot == key.Slot;
            var slot = old.Slot;
            if (old.Hand && !OutfitItemRules.TryParseEquipmentHand(old.Slot, out slot, out _))
                return false;
            while (slot != key.Slot)
            {
                if (!inventory.TryGetSlot(target, slot, out var definition) || definition.DependsOn is not { } parent)
                    return false;
                slot = parent.Id;
            }
            return true;
        }

        bool ResolveHand(string slot, out string live)
        {
            live = slot;
            return !OutfitItemRules.TryParseEquipmentHand(slot, out var provider, out var name) ||
                providers.TryResolveEquipmentHand(target, provider, name, out live);
        }

        bool CanEquip(EntityUid item, (string Slot, bool Hand) key) => key.Hand
            ? ResolveHand(key.Slot, out var hand) && hands.CanPickupToHand(target, item, hand, checkActionBlocker: false)
            : inventory.CanEquipWithoutActor(target, item, key.Slot, out _);

        bool Equip(EntityUid item, (string Slot, bool Hand) key) => key.Hand
            ? ResolveHand(key.Slot, out var hand) && hands.TryPickup(target, item, hand, checkActionBlocker: false, animate: false)
            : inventory.TryEquip(target, item, key.Slot, silent: true, force: true);

        bool RollBack()
        {
            foreach (var old in restored.OrderByDescending(item => Depth((item.Slot, item.Hand))))
            {
                if (old.Hand && ResolveHand(old.Slot, out var hand))
                    hands.TryDrop(target, hand, checkActionBlocker: false, doDropInteraction: false);
                else if (!old.Hand)
                    inventory.TryUnequip(target, old.Slot, silent: true, force: true);
            }
            foreach (var item in spawned)
                _entities.DeleteEntity(item);
            var complete = true;
            foreach (var old in detached.OrderBy(item => Depth((item.Slot, item.Hand))))
            {
                if (old.Hand ? ResolveHand(old.Slot, out var live) && hands.GetHeldItem(target, live) == old.Entity :
                    inventory.TryGetSlotEntity(target, old.Slot, out var current) && current == old.Entity)
                    continue;
                if (!_entities.EntityExists(old.Entity) || !Equip(old.Entity, (old.Slot, old.Hand)))
                    complete = false;
            }
            return complete;
        }
    }
}
