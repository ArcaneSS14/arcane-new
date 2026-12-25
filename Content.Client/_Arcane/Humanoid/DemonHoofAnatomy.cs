using Content.Shared.Body;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Client.Humanoid;

internal static class DemonHoofAnatomy
{
    internal static bool IsNativeShape(VisualOrganMarkingsComponent organ)
        => organ.MarkingData.Group.Id == "Demon" && organ.ShapeLayer is { } layer && DemonLegShape.IsShapeLayer(layer);

    internal static bool CanUsePairedFootwear(BodySystem bodies, IEntityManager entities, EntityUid wearer)
    {
        // This is a whole-garment warp, not separate maps for each limb. Preserve the
        // stock fit while missing a part or wearing a genuine foreign limb/prosthesis.
        // A disguise replicates the visual shape slots, not the physical organs' marking group.
        return HasShape("LegLeft", HumanoidVisualLayers.LLegShape)
               && HasShape("LegRight", HumanoidVisualLayers.RLegShape)
               && HasShape("FootLeft", HumanoidVisualLayers.LFootShape)
               && HasShape("FootRight", HumanoidVisualLayers.RFootShape);

        bool HasShape(ProtoId<OrganCategoryPrototype> slot, HumanoidVisualLayers shape)
            => bodies.GetOrgan(wearer, slot) is { } organ
               && entities.TryGetComponent<VisualOrganMarkingsComponent>(organ, out var markings)
               && markings.ShapeLayer == shape;
    }
}
