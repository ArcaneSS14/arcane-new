using System.Linq;
using Content.Shared.Clothing.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.Clothing.EntitySystems;

public abstract partial class SharedChameleonClothingSystem
{
    /// <summary>
    /// Returns only disguises that the chameleon item itself can select.
    /// </summary>
    public IEnumerable<EntProtoId> GetOutfitDisguises(EntityPrototype item)
    {
        if (!item.TryComp<ChameleonClothingComponent>(out var chameleon, Factory) ||
            !_data.TryGetValue(chameleon.Slot, out var variants))
            return [];

        var tag = chameleon.RequireTag;
        return tag == null ? variants : variants.Where(id => IsValidTarget(ProtoMan.Index(id), chameleon.Slot, tag));
    }

    /// <summary>
    /// Validates a disguise against the same rules as the item's normal interface.
    /// </summary>
    public bool CanUseOutfitDisguise(EntityPrototype item, string disguise) =>
        item.TryComp<ChameleonClothingComponent>(out var chameleon, Factory) &&
        ProtoMan.TryIndex<EntityPrototype>(disguise, out var target) &&
        IsValidTarget(target, chameleon.Slot, chameleon.RequireTag);

    /// <summary>
    /// Gets the display prototype of an existing chameleon item without changing it.
    /// </summary>
    public EntProtoId? GetOutfitDisguise(EntityUid item) =>
        TryComp<ChameleonClothingComponent>(item, out var chameleon) ? chameleon.Default : null;
}
