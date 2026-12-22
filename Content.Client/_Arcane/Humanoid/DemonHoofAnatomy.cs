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
        return IsNative("LegLeft") && IsNative("LegRight") && IsNative("FootLeft") && IsNative("FootRight");

        bool IsNative(ProtoId<OrganCategoryPrototype> slot)
            => bodies.GetOrgan(wearer, slot) is { } organ
               && entities.TryGetComponent<VisualOrganMarkingsComponent>(organ, out var markings)
               && IsNativeShape(markings);
    }
}
