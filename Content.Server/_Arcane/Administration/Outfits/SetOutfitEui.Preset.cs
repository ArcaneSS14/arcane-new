using System.Linq;
using Content.Server.Access.Systems;
using Content.Server.Storage.EntitySystems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Access.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.PDA;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Content.Shared.Storage;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.Administration.UI;

public sealed partial class SetOutfitEui
{
    /// <summary>
    /// Resolves all wearable, hand and storage choices before creating any of their entities.
    /// </summary>
    private bool TryResolvePreset(EntityUid target, IEquipmentLoadout[] layers, List<Replacement> overrides,
        out List<Replacement> plan, out List<(string Slot, EntProtoId Prototype)> contents)
    {
        plan = new();
        contents = new();
        var inventory = _entities.System<InventorySystem>();
        if (!inventory.TryGetSlots(target, out var definitions))
            return false;

        var equipment = OutfitPresetLoadouts.GetEquipment(layers);
        var overlay = overrides.ToDictionary(item => (item.Item.Slot, item.Item.Hand));
        foreach (var (slot, id) in equipment)
        {
            if (overlay.ContainsKey((slot, false)))
                continue;
            if (!_prototypes.TryIndex(id, out var prototype) || prototype.Abstract)
                return false;
            inventory.TryGetSlot(target, slot, out var definition);
            plan.Add(new Replacement(new(slot, id.Id, false), definition, prototype, definition == null));
        }
        plan.AddRange(overrides);

        var providers = _entities.System<ExtraHandsEquipmentSystem>();
        var provided = providers.GetEquipmentHandIds(target);
        var hands = _entities.System<SharedHandsSystem>().EnumerateHands(target)
            .Where(hand => !provided.Contains(hand)).ToList();
        if (_entities.HasComponent<HandsComponent>(target))
        {
            var planned = plan.Where(item => !item.Item.Hand && !item.FloorOnly)
                .ToDictionary(item => item.Item.Slot, StringComparer.Ordinal);
            foreach (var slot in definitions.Where(def => def.ShowInWindow))
            {
                var id = slot.Name.Id;
                var providerHands = planned.TryGetValue(id, out var replacement)
                    ? ExtraHandsEquipmentSystem.GetEquipmentHandDefinitions(replacement.Prototype, _components)
                    : inventory.TryGetSlotEntity(target, id, out var old)
                        ? providers.GetEquipmentHandDefinitions(old.Value) : [];
                foreach (var (name, _) in providerHands)
                    hands.Add(OutfitItemRules.EquipmentHandKey(id, name));
            }
        }

        var next = 0;
        foreach (var id in layers.SelectMany(layer => layer.Inhand))
        {
            var hasHand = next < hands.Count;
            var hand = hasHand ? hands[next++] : string.Empty;
            if (hasHand && overlay.ContainsKey((hand, true)))
                continue;
            if (!_prototypes.TryIndex(id, out var prototype) || prototype.Abstract)
                return false;
            plan.Add(new Replacement(new(hand, id.Id, true), null, prototype, !hasHand));
        }

        foreach (var layer in layers)
        {
            foreach (var (slot, items) in layer.Storage)
            {
                // A custom replacement for the preset's container opts out of its predefined contents.
                if (overlay.TryGetValue((slot.Id, false), out var custom) &&
                    (!equipment.TryGetValue(slot.Id, out var original) || original.Id != custom.Prototype.ID))
                    continue;
                foreach (var id in items)
                {
                    if (!_prototypes.TryIndex(id, out var prototype) || prototype.Abstract ||
                        prototype.TryComp<VirtualItemComponent>(out _, _components) ||
                        prototype.TryComp<UnremoveableComponent>(out _, _components))
                        return false;
                    contents.Add((slot.Id, id));
                }
            }
        }
        return true;
    }

    private int FillPresetStorage(EntityCoordinates floor, Dictionary<string, EntityUid> issuedSlots,
        List<(string Slot, EntProtoId Prototype)> contents)
    {
        var storage = _entities.System<StorageSystem>();
        var itemSlots = _entities.System<ItemSlotsSystem>();
        var onFloor = 0;
        foreach (var (slot, prototype) in contents)
        {
            var item = _entities.SpawnAtPosition(prototype, floor);
            if (issuedSlots.TryGetValue(slot, out var container) &&
                (_entities.TryGetComponent<StorageComponent>(container, out var box)
                    ? storage.Insert(container, item, out _, storageComp: box, playSound: false, stackAutomatically: false)
                    : _entities.HasComponent<ItemSlotsComponent>(container) && itemSlots.TryInsertEmpty(container, item, null, excludeUserAudio: true)))
                continue;
            onFloor++;
        }
        return onFloor;
    }

    private void FinishPreset(EntityUid target, StartingGearPrototype gear,
        (RoleLoadout Loadout, RoleLoadoutPrototype Role)[] roles, bool special, Dictionary<string, EntityUid> issuedSlots)
    {
        if (special)
        {
            foreach (var job in OutfitPresetLoadouts.GetJobs(gear, _prototypes))
            {
                foreach (var effect in job.Special)
                    effect.AfterEquip(target);
            }
        }

        var station = _entities.System<StationSpawningSystem>();
        foreach (var (loadout, role) in roles)
            station.EquipRoleName(target, loadout, role);

        // The native role loadout may have just set a personal or randomized role name.
        if (issuedSlots.TryGetValue("id", out var pdaUid) && _entities.TryGetComponent<PdaComponent>(pdaUid, out var pda) &&
            pda.ContainedId is { } cardId && _entities.TryGetComponent<IdCardComponent>(cardId, out var card))
        {
            _entities.System<IdCardSystem>().TryChangeFullName(cardId, _entities.GetComponent<MetaDataComponent>(target).EntityName);
            _entities.System<SharedPdaSystem>().SetOwner(pdaUid, pda, target, card.FullName ?? string.Empty);
        }

        var equipped = new StartingGearEquippedEvent(target, gear);
        _entities.EventBus.RaiseLocalEvent(target, ref equipped);
    }
}
