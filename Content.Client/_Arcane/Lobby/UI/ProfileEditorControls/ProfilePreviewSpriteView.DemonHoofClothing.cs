using Content.Client.Clothing;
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
            EntMan.AddComponent<DemonHoofClothingPreviewComponent>(PreviewDummy).Hoofed = HasDemonHoofShape(profile);
    }

    private void RefreshDemonHoofClothingPreview(HumanoidCharacterProfile profile)
    {
        if (!EntMan.TryGetComponent<DemonHoofClothingPreviewComponent>(PreviewDummy, out var preview))
            return;

        var hoofed = HasDemonHoofShape(profile);
        if (preview.Hoofed == hoofed)
            return;

        preview.Hoofed = hoofed;
        EntMan.System<ClientClothingSystem>().RefreshDemonHoofPreviewClothing(PreviewDummy);
    }

    // Only the exact four hoof markings on a male Demon opt into the fit.
    private static bool HasDemonHoofShape(HumanoidCharacterProfile profile)
    {
        if (profile.Species.Id != "Demon" || profile.Sex != Sex.Male)
            return false;

        return HasOnlyShape(HumanoidVisualLayers.LLegShape, "DemonLLegHoofed")
            && HasOnlyShape(HumanoidVisualLayers.RLegShape, "DemonRLegHoofed")
            && HasOnlyShape(HumanoidVisualLayers.LFootShape, "DemonLFootHoofed")
            && HasOnlyShape(HumanoidVisualLayers.RFootShape, "DemonRFootHoofed");

        bool HasOnlyShape(HumanoidVisualLayers layer, string expected)
        {
            var found = false;
            foreach (var markings in profile.Appearance.Markings.Values)
            {
                if (!markings.TryGetValue(layer, out var candidates) || candidates.Count == 0)
                    continue;

                if (found || candidates.Count != 1 || candidates[0].MarkingId.Id != expected)
                    return false;

                found = true;
            }

            return found;
        }
    }
}
