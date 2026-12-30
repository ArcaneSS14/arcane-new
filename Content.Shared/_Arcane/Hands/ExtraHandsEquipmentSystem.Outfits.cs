using Content.Shared.Hands.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.Hands.EntitySystems;

public sealed partial class ExtraHandsEquipmentSystem
{
    /// <summary>
    /// Reads the stable hand names and sides defined by an item prototype, before it is equipped.
    /// </summary>
    public static IEnumerable<KeyValuePair<string, Hand>> GetEquipmentHandDefinitions(EntityPrototype prototype, IComponentFactory factory) =>
        prototype.TryComp<ExtraHandsEquipmentComponent>(out var extra, factory) ? extra.Hands : [];

    /// <summary>
    /// Reads the hands supplied by this particular worn item, including runtime changes.
    /// </summary>
    public IEnumerable<KeyValuePair<string, Hand>> GetEquipmentHandDefinitions(EntityUid entity) =>
        TryComp<ExtraHandsEquipmentComponent>(entity, out var extra) ? extra.Hands : [];

    /// <summary>
    /// Resolves a hand defined by the item currently worn in a specific slot to its live identity.
    /// </summary>
    public bool TryResolveEquipmentHand(EntityUid body, string equipmentSlot, string name, out string handId)
    {
        handId = string.Empty;
        if (!_inventory.TryGetSlotEntity(body, equipmentSlot, out var item) ||
            !TryComp<ExtraHandsEquipmentComponent>(item, out var extra) || !extra.Hands.ContainsKey(name))
            return false;

        handId = GetEquipmentHandId(item.Value, name);
        return _hands.TryGetHand(body, handId, out _);
    }
}
