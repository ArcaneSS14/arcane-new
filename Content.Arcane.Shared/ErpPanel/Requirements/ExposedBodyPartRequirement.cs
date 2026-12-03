using Content.Arcane.Shared.ERP;
using Content.Shared.Inventory;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Content.Arcane.Shared.Body.Part;
using Content.Arcane.Shared.Silicons;

namespace Content.Arcane.Shared.ErpPanel.Requirements;

[Serializable, NetSerializable]
public sealed partial class ExposedBodyPartRequirement : InvertableErpRequirement
{
    private static readonly ProtoId<TagPrototype> SkirtTag = "Skirt";

    [DataField(required: true)]
    public ErpBodyPartType Part;

    public override bool IsAvailable(EntityUid uid, IEntityManager entityManager)
    {
        if (entityManager.HasComponent<SiliconInteractableComponent>(uid))
        {
            var exposed = !entityManager.HasComponent<SiliconModestyComponent>(uid);
            return Inverted ? !exposed : exposed;
        }

        var coveringSlots = Part switch
        {
            ErpBodyPartType.Chest => SlotFlags.INNERCLOTHING | SlotFlags.OUTERCLOTHING | SlotFlags.UNDERSHIRT,
            ErpBodyPartType.Groin => SlotFlags.INNERCLOTHING | SlotFlags.OUTERCLOTHING | SlotFlags.UNDERWEAR,
            ErpBodyPartType.Butt => SlotFlags.INNERCLOTHING | SlotFlags.OUTERCLOTHING | SlotFlags.UNDERWEAR | SlotFlags.PLUG,

            _ => SlotFlags.NONE,
        };

        if (coveringSlots == SlotFlags.NONE)
            return false;

        var inventory = entityManager.System<InventorySystem>();
        if (!inventory.TryGetContainerSlotEnumerator(uid, out var slots, coveringSlots))
            return false;

        var isExposed = true;
        var tag = entityManager.System<TagSystem>();

        while (slots.MoveNext(out var containerSlot))
        {
            if (containerSlot?.ContainedEntity is not { } item)
                continue;

            if (Part is ErpBodyPartType.Groin or ErpBodyPartType.Butt
                && entityManager.TryGetComponent<TagComponent>(item, out var tags)
                && tag.HasTag(tags, SkirtTag))
                continue;

            if (entityManager.TryGetComponent<CondomComponent>(item, out var condom) && !condom.Full)
                continue;

            isExposed = false;
            break;
        }

        return Inverted ? !isExposed : isExposed;
    }
}
