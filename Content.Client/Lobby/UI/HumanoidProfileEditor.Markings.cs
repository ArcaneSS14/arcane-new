
// Arcane-Start
using Content.Shared.Humanoid;
using Content.Shared.Preferences;
// Arcane-End

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private void UpdateMarkings()
    {
        if (Profile == null)
        {
            LegShapeRow.Visible = false; // Arcane
            return;
        }

        _markingsModel.OrganProfileData = _markingManager.GetProfileData(Profile.Species, Profile.Sex, Profile.Appearance.SkinColor, Profile.Appearance.EyeColor);
        _markingsModel.OrganData = _markingManager.GetMarkingData(Profile.Species); // Trauma - moved from above because it was breaking the UI when switching species
        _markingsModel.Markings = Profile.Appearance.Markings;
        Markings.EarsAboveHair = Profile.Appearance.EarsAboveHair; // Arcane
    }

    private void OnMarkingChange()
    {
        if (Profile is null)
            return;

        Profile = Profile.WithCharacterAppearance(Profile.Appearance.WithMarkings(_markingsModel.Markings));
        ReloadProfilePreview();
        SetDirty();
    }

    // Arcane-Start
    private void SetLegShape(bool hoofed)
    {
        if (Profile?.Species.Id != "Demon")
            return;

        _markingsModel.SetDemonLegShape(Profile.Appearance, hoofed);
    }

    private void OnMarkingsReset()
    {
        LegShapeRow.Visible = Profile?.Species.Id == "Demon";
        if (Profile?.Species.Id == "Demon")
        {
            var appearance = Profile.Appearance;
            var selected = DemonLegShape.Apply(_markingsModel.Markings, appearance.SkinColor,
                appearance.EyeColor, _prototypeManager);
            LegShapeButton.SelectId(selected ? 1 : 0);
            Markings.UpdateMarkings();
        }

        OnMarkingChange();
    }

    private void OnEarsAboveHairChanged(bool value)
    {
        if (Profile == null)
            return;

        Profile = Profile.WithCharacterAppearance(Profile.Appearance.WithEarsAboveHair(value));
        ReloadProfilePreview();
    }

    private void UpdateMarkingPreview()
    {
        if (Profile == null)
            return;

        SpriteView.ReloadProfilePreview(GetMarkingPreviewProfile());
    }

    private HumanoidCharacterProfile GetMarkingPreviewProfile()
    {
        var profile = Profile!;
        return profile.WithCharacterAppearance(profile.Appearance.WithMarkings(_markingsModel.GetPreviewMarkings()));
    }
    // Arcane-End
}
