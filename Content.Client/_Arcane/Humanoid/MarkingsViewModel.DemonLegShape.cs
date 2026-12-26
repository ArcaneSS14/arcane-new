using Content.Shared.Body;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;

namespace Content.Client.Humanoid;

public sealed partial class MarkingsViewModel
{
    internal bool PairDemonLegs { get; set; }

    internal bool IsPairedDemonShape(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer)
        => PairDemonLegs && OrganData.TryGetValue(organ, out var data)
            && data.Group.Id == "Demon" && DemonLegShape.IsShapeLayer(layer);

    internal void SetDemonLegShape(HumanoidCharacterAppearance appearance, bool hoofed)
    {
        (ProtoId<OrganCategoryPrototype> Organ, HumanoidVisualLayers Layer)[] slots =
        {
            ("FootLeft", HumanoidVisualLayers.LFootShape),
            ("FootRight", HumanoidVisualLayers.RFootShape),
        };

        // Remember each hoof separately, using the same profile-scoped color cache as the marking picker.
        foreach (var (organ, layer) in slots)
        {
            if (DemonLegShape.GetShape(layer, hoofed: true) is { } id && GetMarking(organ, layer, id) is { } marking)
                _previousColors[(organ, layer, id)] = new List<Color>(marking.MarkingColors);
        }

        DemonLegShape.Apply(Markings, appearance.SkinColor, appearance.EyeColor, _prototype, hoofed);

        if (hoofed)
        {
            foreach (var (organ, layer) in slots)
            {
                var selected = SelectedMarkings(organ, layer);
                if (DemonLegShape.GetShape(layer, hoofed: true) is not { } id ||
                    selected is not [var marking] ||
                    marking.MarkingId != id ||
                    !_previousColors.TryGetValue((organ, layer, id), out var colors) ||
                    colors.Count != marking.MarkingColors.Count)
                    continue;

                for (var i = 0; i < colors.Count; i++)
                    marking = marking.WithColorAt(i, colors[i]);

                selected[0] = marking;
            }
        }

        // Notify the editor once, after all four layers and both colors are ready.
        MarkingsReset?.Invoke();
    }
}
