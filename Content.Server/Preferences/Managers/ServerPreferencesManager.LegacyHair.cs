// Arcane-Start
using System.Linq;
using Content.Server.Database;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Content.Arcane.Common.Preferences;

namespace Content.Server.Preferences.Managers;

public sealed partial class ServerPreferencesManager
{
    /// <summary>
    /// The old editor writes these two scalar layers without updating OrganMarkings.
    /// Reconcile only their primary marking and retain additional organs and metadata.
    /// </summary>
    private void ReconcileLegacyHair(Profile profile, ProtoId<SpeciesPrototype> species,
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
    {
        ReconcileLegacyHairLayer(markings, species, HumanoidVisualLayers.Hair,
            LegacyHairStyleIds.ToCurrent(profile.HairName),
            profile.HairColor, HairStyles.DefaultHairStyle);
        ReconcileLegacyHairLayer(markings, species, HumanoidVisualLayers.FacialHair,
            profile.FacialHairName, profile.FacialHairColor, HairStyles.DefaultFacialHairStyle);
    }

    private void ReconcileLegacyHairLayer(
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings,
        ProtoId<SpeciesPrototype> species, HumanoidVisualLayers layer, string name, string color,
        ProtoId<MarkingPrototype> emptyStyle)
    {
        // A missing or malformed scalar color must not replace the structured marking.
        if (string.IsNullOrEmpty(name) || string.IsNullOrWhiteSpace(color)
            || !Color.TryFromHex(color, out var selectedColor))
            return;
        var organData = _marking.GetMarkingData(species);
        ProtoId<OrganCategoryPrototype>? expectedOrgan = null;
        foreach (var (organ, data) in organData)
        {
            if (!data.Layers.Contains(layer))
                continue;

            expectedOrgan = organ;
            break;
        }

        if (expectedOrgan is not { } target)
            return;

        if (markings.TryGetValue(target, out var targetLayers)
            && targetLayers.TryGetValue(layer, out var existing) && existing.Count > 0)
        {
            var previous = existing[0];
            // Only the species' primary occurrence projects these old scalar fields.
            // A matching secondary mark does not mean that this occurrence is current.
            if (previous.MarkingId.Id == name && previous.MarkingColors.FirstOrDefault() == selectedColor)
                return;
            var colors = previous.MarkingId.Id == name && previous.MarkingColors.Count > 0
                ? previous.MarkingColors.ToList()
                : new List<Color> { selectedColor };
            colors[0] = selectedColor;
            existing[0] = new Marking(name, colors)
            {
                IsChildMarking = previous.IsChildMarking,
                Forced = previous.Forced,
                PixelPaint = previous.MarkingId.Id == name ? previous.PixelPaint : null,
            };
            return;
        }

        // An empty new layer projects the old bald/shaved default; keep it empty.
        if (name == emptyStyle.Id)
            return;

        if (targetLayers == null)
            markings[target] = targetLayers = new();
        if (!targetLayers.TryGetValue(layer, out var targetList))
            targetLayers[layer] = targetList = new();
        targetList.Add(new Marking(name, [selectedColor]));
    }
}
// Arcane-End
