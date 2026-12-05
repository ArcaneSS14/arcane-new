// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
// Arcane-Start
using Content.Shared.Body;
using Robust.Shared.Prototypes;
// Arcane-End

namespace Content.Client.Humanoid;

/// <summary>
/// Trauma - store previous colors for each layer too so switching hair styles keeps the color.
/// </summary>
public sealed partial class MarkingsViewModel
{
    private readonly Dictionary<(ProtoId<OrganCategoryPrototype>, HumanoidVisualLayers), List<Color>> _previousLayerColors = new(); // Arcane-Edit: layer key > organ and layer key

    private List<Color>? GetPreviousColors(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer, MarkingPrototype marking) // Arcane-Edit: public layer lookup > private organ and layer lookup
    {
        // Arcane-Start
        var isFelinidEars = layer == HumanoidVisualLayers.HeadTop
            && _organData.TryGetValue(organ, out var data) && data.Group.Id == "Felinid";
        if (!isFelinidEars && layer is not (HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair
            or HumanoidVisualLayers.HairSpecial or HumanoidVisualLayers.FacialHairSpecial))
            return null;
        // Arcane-End

        if (!_previousLayerColors.TryGetValue((organ, layer), out var colors)) // Arcane-Edit: layer lookup > organ and layer lookup
            return null;

        if (colors.Count != marking.Sprites.Count)
            return null; // not compatible with this marking, can't use it

        return colors;
    }
}
