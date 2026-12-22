using Content.Shared.Body;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid;

/// <summary>
/// A single profile choice stored in the four existing organ layers. Donor markings remain independent.
/// </summary>
public static class DemonLegShape
{
    private static readonly (ProtoId<OrganCategoryPrototype> Organ, HumanoidVisualLayers Layer,
        ProtoId<MarkingPrototype> Normal, ProtoId<MarkingPrototype> Hoof)[] Parts =
    [
        ("LegLeft", HumanoidVisualLayers.LLegShape, "DemonLLegDefault", "DemonLLegHoofed"),
        ("LegRight", HumanoidVisualLayers.RLegShape, "DemonRLegDefault", "DemonRLegHoofed"),
        ("FootLeft", HumanoidVisualLayers.LFootShape, "DemonLFootDefault", "DemonLFootHoofed"),
        ("FootRight", HumanoidVisualLayers.RFootShape, "DemonRFootDefault", "DemonRFootHoofed"),
    ];

    public static bool IsShapeLayer(HumanoidVisualLayers layer)
        => Array.Exists(Parts, part => part.Layer == layer);

    public static bool IsHoofed(Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
        => Array.Exists(Parts, part =>
            markings.TryGetValue(part.Organ, out var layers) &&
            layers.TryGetValue(part.Layer, out var shapes) &&
            shapes.Exists(shape => shape.MarkingId == part.Hoof));

    public static ProtoId<MarkingPrototype>? GetShape(HumanoidVisualLayers layer, bool hoofed)
    {
        foreach (var part in Parts)
        {
            if (part.Layer == layer)
                return hoofed ? part.Hoof : part.Normal;
        }

        return null;
    }

    /// <summary>
    /// Preserve a legacy selection even when the player changed only a leg or only a foot.
    /// </summary>
    public static bool Apply(
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings,
        Color skin, Color eyes, IPrototypeManager prototypes, bool? hoofed = null)
    {
        var selected = hoofed ?? IsHoofed(markings);

        foreach (var (organ, layer, normal, hoof) in Parts)
        {
            if (!markings.TryGetValue(organ, out var layers))
                markings[organ] = layers = new();

            var id = selected ? hoof : normal;
            if (layers.TryGetValue(layer, out var current) && current.Count == 1 && current[0].MarkingId == id)
                continue;

            var colors = MarkingColoring.GetMarkingLayerColors(prototypes.Index(id), skin, eyes, []);
            layers[layer] = new List<Marking> { new(id, colors) };
        }

        return selected;
    }
}
