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
        // Notify the editor once, after all four layers agree. Leave unrelated markings untouched.
        DemonLegShape.Apply(Markings, appearance.SkinColor, appearance.EyeColor, _prototype, hoofed);
        MarkingsReset?.Invoke();
    }
}
