using Content.Shared.Body;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Client.Humanoid;

internal enum DemonHoofSides : byte { Left, Right, Both }

/// <summary>
/// Recognizes complete leg-and-foot pairs on both local dolls and replicated bodies.
/// </summary>
internal static class DemonHoofAnatomy
{
    internal static DemonHoofSides? FromBody(BodySystem bodies, IEntityManager entities, EntityUid wearer)
    {
        return (
            Shape("LegLeft", HumanoidVisualLayers.LLegShape), Shape("FootLeft", HumanoidVisualLayers.LFootShape),
            Shape("LegRight", HumanoidVisualLayers.RLegShape), Shape("FootRight", HumanoidVisualLayers.RFootShape)) switch
        {
            ("DemonLLegHoofed", "DemonLFootHoofed", "DemonRLegHoofed", "DemonRFootHoofed") => DemonHoofSides.Both,
            ("DemonLLegHoofed", "DemonLFootHoofed", "DemonRLegDefault", "DemonRFootDefault") => DemonHoofSides.Left,
            ("DemonLLegDefault", "DemonLFootDefault", "DemonRLegHoofed", "DemonRFootHoofed") => DemonHoofSides.Right,
            _ => null,
        };

        string? Shape(ProtoId<OrganCategoryPrototype> category, HumanoidVisualLayers layer)
            => bodies.GetOrgan(wearer, category) is { } organ
               && entities.TryGetComponent<VisualOrganMarkingsComponent>(organ, out var markings)
               && markings.Markings.TryGetValue(layer, out var candidates) && candidates.Count == 1
                ? candidates[0].MarkingId.Id : null;
    }
}
