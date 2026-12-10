using System.Linq;
using Content.Server.Access.Systems;
using Content.Server.Clothing.Systems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Access.Components;
using Content.Shared.Armor;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Whitelist;
using Content.Shared.Database;
using Robust.Shared.Prototypes;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    private sealed record RemovedItem(string Slot, bool Hand, EntityUid Entity);

    /// <summary>Prepares the post-issuance inventory, including old dependent gear that must survive a parent swap.</summary>
    private bool TryPrepareInventory(EntityUid target, List<Replacement> plan, bool preset,
        out Dictionary<string, int> depths, out List<RemovedItem> removed, out HashSet<string> preserved)
    {
        depths = new(StringComparer.Ordinal);
        removed = new();
        var kept = new HashSet<string>(StringComparer.Ordinal);
        preserved = kept;
        var inventory = _entities.System<InventorySystem>();
        var hands = _entities.System<SharedHandsSystem>();
        var whitelists = _entities.System<EntityWhitelistSystem>();
        if (!inventory.TryGetSlots(target, out var definitions))
            return false;

        var byName = definitions.ToDictionary(slot => slot.Name.Id, StringComparer.Ordinal);
        var planned = plan.Where(item => !item.Item.Hand).ToDictionary(item => item.Item.Slot, StringComparer.Ordinal);
        var worn = new Dictionary<string, EntityUid>(StringComparer.Ordinal);
        foreach (var slot in definitions)
        {
            if (inventory.TryGetSlotEntity(target, slot.Name.Id, out var entity))
                worn.Add(slot.Name.Id, entity.Value);

            var depth = 0;
            var dependency = slot.DependsOn;
            while (dependency is { } parent && byName.TryGetValue(parent.Id, out var prerequisite))
            {
                if (++depth >= definitions.Length)
                    return false;
                dependency = prerequisite.DependsOn;
            }
            depths.Add(slot.Name.Id, depth);
        }

        foreach (var slot in definitions)
        {
            var id = slot.Name.Id;
            if (!worn.TryGetValue(id, out var old))
                continue;

            if (planned.ContainsKey(id))
            {
                removed.Add(new RemovedItem(id, false, old));
                continue;
            }

            var dependency = slot.DependsOn;
            while (dependency is { } parent && byName.TryGetValue(parent.Id, out var prerequisite))
            {
                if (planned.ContainsKey(parent.Id))
                {
                    removed.Add(new RemovedItem(id, false, old));
                    preserved.Add(id);
                    break;
                }
                dependency = prerequisite.DependsOn;
            }
            if (preset && !preserved.Contains(id))
                removed.Add(new RemovedItem(id, false, old));
        }

        var removedEquipment = removed.Select(item => item.Entity).ToHashSet();
        var equipmentHands = _entities.System<ExtraHandsEquipmentSystem>();
        var retiringHands = removedEquipment.Count == 0
            ? new HashSet<string>()
            : equipmentHands.GetEquipmentHandIds(target, removedEquipment);
        foreach (var replacement in plan)
        {
            if (!replacement.Item.Hand)
            {
                if (!DependenciesFit(replacement.Slot!, replacement.Prototype, null))
                    return false;
            }
            else if (OutfitItemRules.TryParseEquipmentHand(replacement.Item.Slot, out var equipmentSlot, out var handName))
            {
                if (!_entities.HasComponent<HandsComponent>(target) ||
                    !byName.TryGetValue(equipmentSlot, out var definition) || !definition.ShowInWindow)
                    return false;

                if (planned.TryGetValue(equipmentSlot, out var provider))
                {
                    if (!ExtraHandsEquipmentSystem.GetEquipmentHandDefinitions(provider.Prototype, _components)
                            .Any(entry => entry.Key == handName))
                        return false;
                }
                else
                {
                    if (preset && !preserved.Contains(equipmentSlot) ||
                        !equipmentHands.TryResolveEquipmentHand(target, equipmentSlot, handName, out var liveId))
                        return false;

                    retiringHands.Add(liveId);
                }
            }
            else
            {
                retiringHands.Add(replacement.Item.Slot);
            }
        }

        // Detach held items before unequipping the gear that owns their hand containers.
        foreach (var slot in retiringHands)
        {
            if (hands.GetHeldItem(target, slot) is not { } held)
                continue;

            // Virtual items are bound to another interaction and cannot be restored as ordinary gear.
            if (hands.GetHeldItem(target, slot, hideVirtualItems: true) == null ||
                !hands.CanDropHeld(target, slot, checkActionBlocker: false))
                return false;
            removed.Add(new RemovedItem(slot, true, held));
        }

        foreach (var id in preserved)
        {
            if (!DependenciesFit(byName[id], null, worn[id]))
                return false;
        }
        return true;

        bool DependenciesFit(SlotDefinition slot, EntityPrototype? prototype, EntityUid? actual)
        {
            if (slot.DependsOn is not { } prerequisite)
                return true;

            var parentId = prerequisite.Id;
            planned.TryGetValue(parentId, out var parentReplacement);
            var parentPrototype = parentReplacement?.Prototype;
            var liveParent = worn.TryGetValue(parentId, out var entity) ? entity : (EntityUid?) null;
            if (parentPrototype == null && (liveParent == null || preset && !kept.Contains(parentId)))
                return false;

            if (slot.DependsOnComponents is not { } required)
                return true;

            foreach (var (_, entry) in required)
            {
                if (parentPrototype != null
                        ? !parentPrototype.Components.ContainsKey(_components.GetComponentName(entry.Component.GetType()))
                        : !_entities.HasComponent(liveParent!.Value, entry.Component.GetType()))
                    return false;
            }

            AllowSuitStorageComponent? storage;
            if (parentPrototype != null)
                parentPrototype.TryComp(out storage, _components);
            else
                _entities.TryGetComponent(liveParent, out storage);

            return storage == null || (actual is { } item
                ? !whitelists.IsWhitelistFailOrNull(storage.Whitelist, item)
                : !whitelists.IsWhitelistFailOrNull(storage.Whitelist, prototype!));
        }
    }

    /// <summary>Issues the plan atomically with respect to the old equipment whenever restoration is possible.</summary>
    private bool ApplyReplacements(EntityUid target, List<Replacement> plan, bool preset, out bool changed)
    {
        changed = false;
        if (!TryPrepareInventory(target, plan, preset, out var depths, out var removal, out var preserved))
            return false;

        var inventory = _entities.System<InventorySystem>();
        var hands = _entities.System<SharedHandsSystem>();
        var equipmentHands = _entities.System<ExtraHandsEquipmentSystem>();
        var transform = _entities.System<SharedTransformSystem>();
        var chameleons = _entities.System<ChameleonClothingSystem>();
        var coords = _entities.GetComponent<TransformComponent>(target).Coordinates;
        var spawned = new List<(Replacement Replacement, EntityUid Entity)>();
        var detached = new List<RemovedItem>();
        var order = removal.OrderByDescending(item => Depth(item.Slot, item.Hand)).ToArray();
        var toRestore = new List<RemovedItem>();
        var wanted = new List<(string Slot, bool Hand, EntityUid Entity)>();
        var replacedSlots = plan.Where(item => !item.Item.Hand).Select(item => item.Item.Slot).ToHashSet(StringComparer.Ordinal);
        foreach (var replacement in plan)
        {
            var selection = replacement.Item;
            var entity = _entities.SpawnAtPosition(replacement.Prototype.ID, coords);
            spawned.Add((replacement, entity));
            if (selection.Disguise != null)
                chameleons.SetSelectedPrototype(entity, selection.Disguise);
            if (!string.IsNullOrWhiteSpace(selection.CustomName))
                chameleons.SetOutfitItemName(entity, selection.CustomName.Trim());

            // Live-check all replacements whose prerequisites already exist. The remaining items are
            // checked after equipping their new parent and rolled back together on any refusal.
            var canEquip = selection.Hand
                ? OutfitItemRules.TryParseEquipmentHand(selection.Slot, out _, out _) ||
                  hands.GetHeldItem(target, selection.Slot) != null ||
                  hands.CanPickupToHand(target, entity, selection.Slot, checkActionBlocker: false)
                : (replacement.Slot!.DependsOn is { } parent &&
                   DependsOnChanged(parent.Id)) ||
                  inventory.CanEquipWithoutActor(target, entity, selection.Slot, out _, assumeEmpty: true);
            if (!canEquip)
            {
                DeleteSpawned();
                return false;
            }
            wanted.Add((selection.Slot, selection.Hand, entity));
        }

        foreach (var old in order)
        {
            var removed = old.Hand
                ? hands.TryDrop(target, old.Slot, checkActionBlocker: false, doDropInteraction: false)
                : inventory.TryUnequip(target, old.Slot, silent: true, force: true);
            if (!removed)
            {
                changed = !RollBack();
                return false;
            }

            detached.Add(old);
            transform.DetachEntity(old.Entity);
            if (!old.Hand && preserved.Contains(old.Slot))
                wanted.Add((old.Slot, false, old.Entity));
        }

        foreach (var item in wanted.OrderBy(item => Depth(item.Slot, item.Hand)))
        {
            if (!item.Hand && preserved.Contains(item.Slot))
                transform.DropNextTo(item.Entity, target);

            var equipped = item.Hand
                ? TryEquipHand(item.Entity, item.Slot)
                : inventory.CanEquipWithoutActor(target, item.Entity, item.Slot, out _) &&
                  inventory.TryEquip(target, item.Entity, item.Slot, silent: true, force: true);
            if (!equipped)
            {
                changed = !RollBack();
                return false;
            }

            if (!item.Hand && preserved.Contains(item.Slot))
                toRestore.Add(new RemovedItem(item.Slot, false, item.Entity));
        }

        // Commit the swap by dropping displaced player items intact, including their contents.
        foreach (var old in detached)
        {
            if (old.Hand || !preserved.Contains(old.Slot))
                transform.DropNextTo(old.Entity, target);
        }

        if (preset)
            SetIssuedPdaOwner();
        changed = detached.Count > 0 || spawned.Count > 0;
        foreach (var (replacement, entity) in spawned)
        {
            _logs.Add(LogType.AdminCommands, LogImpact.Medium,
                $"Admin {Player.Name} equipped {_entities.ToPrettyString(target)} with {_entities.ToPrettyString(entity)} in {replacement.Item.Slot}");
        }
        return true;

        int Depth(string slot, bool hand) => hand ? depths.Count : depths[slot];

        bool TryEquipHand(EntityUid entity, string slot)
        {
            // The replacement provider has been equipped by now and owns a new hand container.
            if (OutfitItemRules.TryParseEquipmentHand(slot, out var provider, out var name) &&
                !equipmentHands.TryResolveEquipmentHand(target, provider, name, out slot))
                return false;

            return hands.TryPickup(target, entity, slot, checkActionBlocker: false, animate: false);
        }

        bool DependsOnChanged(string slot)
        {
            while (inventory.TryGetSlot(target, slot, out var definition))
            {
                if (replacedSlots.Contains(slot) || preserved.Contains(slot))
                    return true;
                if (definition.DependsOn is not { } parent)
                    return false;
                slot = parent.Id;
            }
            return false;
        }

        void DeleteSpawned()
        {
            foreach (var (_, entity) in spawned)
                _entities.DeleteEntity(entity);
        }

        bool RollBack()
        {
            // Detach restored children before deleting their new parent, then restore all old
            // entities parent-first. If an event vetoes restoration, keep that item in the world.
            foreach (var old in toRestore.OrderByDescending(item => Depth(item.Slot, item.Hand)))
            {
                if (inventory.TryUnequip(target, old.Slot, silent: true, force: true))
                    transform.DetachEntity(old.Entity);
            }

            DeleteSpawned();
            var restored = true;
            foreach (var old in detached.OrderBy(item => Depth(item.Slot, item.Hand)))
            {
                if (!old.Hand && inventory.TryGetSlotEntity(target, old.Slot, out var current) && current == old.Entity)
                    continue;
                if (!_entities.EntityExists(old.Entity))
                {
                    restored = false;
                    continue;
                }

                transform.DropNextTo(old.Entity, target);
                restored &= old.Hand
                    ? hands.TryPickup(target, old.Entity, old.Slot, checkActionBlocker: false, animate: false)
                    : inventory.TryEquip(target, old.Entity, old.Slot, silent: true, force: true);
            }
            return restored;
        }

        void SetIssuedPdaOwner()
        {
            var idSlot = spawned.Find(item => !item.Replacement.Item.Hand && item.Replacement.Item.Slot == "id");
            if (idSlot == default || !_entities.TryGetComponent<PdaComponent>(idSlot.Entity, out var pda) ||
                pda.ContainedId is not { } cardId || !_entities.TryGetComponent<IdCardComponent>(cardId, out var card))
                return;

            var name = _entities.GetComponent<MetaDataComponent>(target).EntityName;
            _entities.System<IdCardSystem>().TryChangeFullName(cardId, name);
            _entities.System<SharedPdaSystem>().SetOwner(idSlot.Entity, pda, cardId, card.FullName ?? string.Empty);
        }
    }
}
