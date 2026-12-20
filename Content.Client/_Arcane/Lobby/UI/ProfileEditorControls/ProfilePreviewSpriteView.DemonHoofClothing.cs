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
            EntMan.AddComponent<DemonHoofClothingPreviewComponent>(PreviewDummy).HoofedSex = GetDemonHoofSex(profile);
    }

    private void RefreshDemonHoofClothingPreview(HumanoidCharacterProfile profile)
    {
        if (!EntMan.TryGetComponent<DemonHoofClothingPreviewComponent>(PreviewDummy, out var preview))
            return;

        var hoofedSex = GetDemonHoofSex(profile);
        if (preview.HoofedSex == hoofedSex)
            return;

        preview.HoofedSex = hoofedSex;
        EntMan.System<ClientClothingSystem>().RefreshDemonHoofPreviewClothing(PreviewDummy);
    }

    // All supported Demon sexes use the same four hoof markings and keep mixed legs stock.
    private static Sex? GetDemonHoofSex(HumanoidCharacterProfile profile)
    {
        if (profile.Species.Id != "Demon" || profile.Sex is not (Sex.Male or Sex.Female or Sex.Futanari))
            return null;

        return HasOnlyShape(HumanoidVisualLayers.LLegShape, "DemonLLegHoofed")
            && HasOnlyShape(HumanoidVisualLayers.RLegShape, "DemonRLegHoofed")
            && HasOnlyShape(HumanoidVisualLayers.LFootShape, "DemonLFootHoofed")
            && HasOnlyShape(HumanoidVisualLayers.RFootShape, "DemonRFootHoofed")
            ? profile.Sex
            : null;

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
