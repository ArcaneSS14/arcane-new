using System.Linq;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Content.Shared.Storage;

using Content.Trauma.Common.Knowledge.Systems;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    /// <summary>Resolves every layer before spawning, so an overridden item is never created.</summary>
    private bool TryResolvePreset(EntityUid target, StartingGearPrototype gear, HumanoidCharacterProfile profile,
        List<Replacement> overrides, out List<Replacement> plan, out IEquipmentLoadout[] layers, out OutfitEditorError? error)
    {
        plan = new();
        error = null;
        layers = OutfitPresetLoadouts.GetLayers(gear, profile, _prototypes).ToArray();
        var inventory = _entities.System<InventorySystem>();
        var hands = _entities.System<SharedHandsSystem>();
        // Applying a preset unequips all current gear, even dependencies later put back.
        var equipmentHands = _entities.System<ExtraHandsEquipmentSystem>().GetEquipmentHandIds(target);
        var handNames = hands.EnumerateHands(target).Take(OutfitItemRules.MaxItems)
            .Where(hand => !equipmentHands.Contains(hand)).ToArray();
        var nextHand = 0;
        var defaults = new Dictionary<(string Slot, bool Hand), Replacement>();
        var overlay = overrides.ToDictionary(item => (item.Item.Slot, item.Item.Hand));
        foreach (var layer in layers)
        {
            foreach (var (slotId, prototypeId) in layer.Equipment)
            {
                if (overlay.ContainsKey((slotId.Id, false)) || !inventory.TryGetSlot(target, slotId.Id, out var slot))
                    continue;

                if (!_prototypes.TryIndex(prototypeId, out var prototype) || prototype.Abstract)
                    return false;

                defaults[(slotId.Id, false)] = new Replacement(new OutfitItemSelection(slotId.Id, prototype.ID, false), slot, prototype);
            }

            foreach (var prototypeId in layer.Inhand)
            {
                if (nextHand >= handNames.Length)
                {
                    error = OutfitEditorError.InsufficientHands;
                    return false;
                }

                var hand = handNames[nextHand++];
                if (overlay.ContainsKey((hand, true)))
                    continue;

                if (!_prototypes.TryIndex(prototypeId, out var prototype) || prototype.Abstract)
                    return false;

                defaults[(hand, true)] = new Replacement(new OutfitItemSelection(hand, prototype.ID, true), null, prototype);
            }
        }

        foreach (var item in overrides)
            defaults[(item.Item.Slot, item.Item.Hand)] = item;
        plan.AddRange(defaults.Values);
        return true;
    }

    private void FillPresetStorage(EntityUid target, IEquipmentLoadout[] layers, List<Replacement> plan, List<Replacement> overrides)
    {
        var writable = plan.Where(item => !item.Item.Hand).Select(item => item.Item.Slot).ToHashSet(StringComparer.Ordinal);
        if (overrides.Count != 0)
        {
            var defaultGear = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var layer in layers)
            {
                foreach (var (slot, prototype) in layer.Equipment)
                    defaultGear[slot.Id] = prototype.Id;
            }

            foreach (var item in overrides)
            {
                if (!item.Item.Hand && defaultGear.GetValueOrDefault(item.Item.Slot) != item.Prototype.ID)
                    writable.Remove(item.Item.Slot);
            }
        }
        var inventory = _entities.System<InventorySystem>();
        var storage = _entities.System<StorageSystem>();
        var itemSlots = _entities.System<ItemSlotsSystem>();
        var coords = _entities.GetComponent<TransformComponent>(target).Coordinates;
        foreach (var layer in layers)
        {
            foreach (var (slot, contents) in layer.Storage)
            {
                if (!writable.Contains(slot.Id) || !inventory.TryGetSlotEntity(target, slot.Id, out var container) ||
                    !_entities.TryGetComponent<StorageComponent>(container, out var box) &&
                    !_entities.HasComponent<ItemSlotsComponent>(container))
                    continue;

                foreach (var prototype in contents)
                {
                    var item = _entities.SpawnAtPosition(prototype, coords);
                    var inserted = box != null
                        ? storage.Insert(container.Value, item, out _, storageComp: box, playSound: false, stackAutomatically: false)
                        : itemSlots.TryInsertEmpty(container.Value, item, null, excludeUserAudio: true);
                    if (!inserted)
                        _entities.DeleteEntity(item);
                }
            }
        }
    }

    private void FinishPreset(EntityUid target, StartingGearPrototype gear, HumanoidCharacterProfile profile, bool special)
    {
        if (special)
        {
            _entities.System<CommonKnowledgeSystem>().ClearRoleBonuses(target);
            foreach (var job in OutfitPresetLoadouts.GetJobs(gear, _prototypes))
            {
                foreach (var effect in job.Special)
                    effect.AfterEquip(target);
            }
        }

        var station = _entities.System<StationSpawningSystem>();
        foreach (var (loadout, role) in OutfitPresetLoadouts.GetRoles(gear, profile, _prototypes))
            station.EquipRoleName(target, loadout, role);

        var equipped = new StartingGearEquippedEvent(target, gear);
        _entities.EventBus.RaiseLocalEvent(target, ref equipped);
    }
}
