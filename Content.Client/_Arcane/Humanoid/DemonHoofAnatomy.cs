using Content.Shared.Body;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Client.Humanoid;

internal enum DemonHoofSides : byte { Left, Right, Both }

internal readonly record struct DemonHoofFit(Sex Sex, DemonHoofSides Sides);

/// <summary>Recognizes only complete, unambiguous Arcana leg-and-foot pairs.</summary>
internal static class DemonHoofAnatomy
{
    internal static DemonHoofFit? FromBody(BodySystem bodies, IEntityManager entities, EntityUid wearer, Sex sex)
    {
        return Match(sex,
            Shape("LegLeft", HumanoidVisualLayers.LLegShape), Shape("FootLeft", HumanoidVisualLayers.LFootShape),
            Shape("LegRight", HumanoidVisualLayers.RLegShape), Shape("FootRight", HumanoidVisualLayers.RFootShape));

        string? Shape(ProtoId<OrganCategoryPrototype> category, HumanoidVisualLayers layer)
            => bodies.GetOrgan(wearer, category) is { } organ
               && entities.TryGetComponent<VisualOrganMarkingsComponent>(organ, out var markings)
               && markings.Markings.TryGetValue(layer, out var candidates) && candidates.Count == 1
                ? candidates[0].MarkingId.Id : null;
    }

    internal static DemonHoofFit? Match(Sex sex, string? leftLeg, string? leftFoot, string? rightLeg, string? rightFoot)
    {
        return (leftLeg, leftFoot, rightLeg, rightFoot) switch
        {
            ("DemonLLegHoofed", "DemonLFootHoofed", "DemonRLegHoofed", "DemonRFootHoofed") => new(sex, DemonHoofSides.Both),
            ("DemonLLegHoofed", "DemonLFootHoofed", "DemonRLegDefault", "DemonRFootDefault") => new(sex, DemonHoofSides.Left),
            ("DemonLLegDefault", "DemonLFootDefault", "DemonRLegHoofed", "DemonRFootHoofed") => new(sex, DemonHoofSides.Right),
            _ => null,
        };
    }
}
