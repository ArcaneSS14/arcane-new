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
    private readonly Dictionary<(ProtoId<OrganCategoryPrototype>, HumanoidVisualLayers), List<Color>> _previousLayerColors = new(); // Arcane-Edit: separate organs

    private List<Color>? GetPreviousColors(ProtoId<OrganCategoryPrototype> organ, HumanoidVisualLayers layer, MarkingPrototype marking) // Arcane-Edit: separate organs
    {
        // Arcane-Start
        if (layer is not (HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair
            or HumanoidVisualLayers.HairSpecial or HumanoidVisualLayers.FacialHairSpecial))
            return null;
        // Arcane-End

        if (!_previousLayerColors.TryGetValue((organ, layer), out var colors)) // Arcane-Edit: separate organs
            return null;

        if (colors.Count != marking.Sprites.Count)
            return null; // not compatible with this marking, can't use it

        return colors;
    }
}
