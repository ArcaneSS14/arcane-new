using Content.Client.Clothing;
using Content.Client.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Preferences;

namespace Content.Client.Lobby.UI.ProfileEditorControls;

public sealed partial class ProfilePreviewSpriteView
{
    // Only the character editor opts in; the lobby card and other uses of this control stay unchanged.
    internal bool EnableDemonHoofClothingPreview { get; set; }

    private void MarkDemonHoofClothingPreviewDummy(HumanoidCharacterProfile profile)
    {
        if (profile.Species.Id == "Demon")
            EntMan.AddComponent<DemonHoofClothingPreviewComponent>(PreviewDummy).Fit = GetDemonHoofFit(profile);
    }

    private void RefreshDemonHoofClothingPreview(HumanoidCharacterProfile profile)
    {
        if (!EntMan.TryGetComponent<DemonHoofClothingPreviewComponent>(PreviewDummy, out var preview))
            return;

        var fit = GetDemonHoofFit(profile);
        if (preview.Fit == fit)
            return;

        preview.Fit = fit;
        EntMan.System<ClientClothingSystem>().RefreshDemonHoofPreviewClothing(PreviewDummy);
    }

    // The local doll is updated from the profile rather than from networked organs.
    private static DemonHoofFit? GetDemonHoofFit(HumanoidCharacterProfile profile)
    {
        if (profile.Species.Id != "Demon" || profile.Sex is not (Sex.Male or Sex.Female or Sex.Futanari))
            return null;

        return DemonHoofAnatomy.Match(profile.Sex,
            Shape(HumanoidVisualLayers.LLegShape), Shape(HumanoidVisualLayers.LFootShape),
            Shape(HumanoidVisualLayers.RLegShape), Shape(HumanoidVisualLayers.RFootShape));

        string? Shape(HumanoidVisualLayers layer)
        {
            string? found = null;
            foreach (var markings in profile.Appearance.Markings.Values)
            {
                if (!markings.TryGetValue(layer, out var candidates) || candidates.Count == 0)
                    continue;

                if (found != null || candidates.Count != 1)
                    return null;

                found = candidates[0].MarkingId.Id;
            }

            return found;
        }
    }
}
