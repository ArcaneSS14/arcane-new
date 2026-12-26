using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._Arcane.Administration.Outfits;

/// <summary>
/// Filters the custom outfit catalogue without spawning an entity for every candidate.
/// Actual equipping still checks the live target on the server.
/// </summary>
public static class OutfitItemRules
{
    public const int MaxItems = 32;
    public const int MaxIdentifierLength = 128;
    public const int MaxItemNameLength = 80;

    /// <summary>
    /// Builds a portable identifier for a hand on equipment worn in the given inventory slot.
    /// </summary>
    public static string EquipmentHandKey(string equipmentSlot, string handName) => $"@{equipmentSlot}/{handName}";

    /// <summary>
    /// Reads the equipment slot and prototype-local hand name from a portable identifier.
    /// </summary>
    public static bool TryParseEquipmentHand(string key, out string equipmentSlot, out string handName)
    {
        var separator = key.IndexOf('/');
        if (key.Length > 0 && key[0] == '@' && separator > 1 && separator < key.Length - 1)
        {
            equipmentSlot = key[1..separator];
            handName = key[(separator + 1)..];
            return true;
        }

        equipmentSlot = handName = string.Empty;
        return false;
    }

    public static bool IsItem(EntityPrototype prototype, IComponentFactory factory) =>
        !prototype.Abstract && !prototype.HideSpawnMenu && prototype.TryComp<ItemComponent>(out _, factory);

    public static bool Fits(EntityPrototype prototype, SlotDefinition slot, IComponentFactory factory,
        IPrototypeManager prototypes, EntityWhitelistSystem whitelists)
    {
        if (!IsItem(prototype, factory) || slot.SlotFlags is SlotFlags.NONE or SlotFlags.PREVENTEQUIP ||
            whitelists.IsWhitelistFail(slot.Whitelist, prototype) || whitelists.IsWhitelistPass(slot.Blacklist, prototype))
            return false;

        if (prototype.TryComp<ClothingComponent>(out var clothing, factory) &&
            clothing.Slots.HasFlag(slot.SlotFlags))
            return true;

        return slot.SlotFlags.HasFlag(SlotFlags.POCKET) &&
            prototype.TryComp<ItemComponent>(out var item, factory) &&
            prototypes.TryIndex(item.Size, out var itemSize) &&
            prototypes.TryIndex(InventorySystem.PocketableItemSize, out var pocketSize) && itemSize <= pocketSize;
    }
}
