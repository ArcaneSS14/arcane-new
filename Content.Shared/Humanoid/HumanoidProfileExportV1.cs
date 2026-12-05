// <Trauma>
using Content.Goobstation.Common.Barks;
// </Trauma>
using System.Numerics;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Traits;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Content.Arcane.Common.Preferences; // Arcane

namespace Content.Shared.Humanoid;

/// <summary>
/// Holds all of the data for importing / exporting character profiles.
/// </summary>
[DataDefinition]
public sealed partial class HumanoidProfileExportV1
{
    [DataField]
    public string ForkId;

    [DataField]
    public int Version = 1;

    [DataField(required: true)]
    public HumanoidCharacterProfileV1 Profile = default!;

    public HumanoidProfileExportV2 ToV2()
    {
        return new()
        {
            ForkId = ForkId,
            Version = 2,
            Profile = Profile.ToV2()
        };
    }
}

[DataDefinition, Serializable]
public sealed partial class HumanoidCharacterProfileV1
{
    [DataField("_jobPriorities")]
    public Dictionary<ProtoId<JobPrototype>, JobPriority> JobPriorities = new();

    [DataField("_antagPreferences")]
    public HashSet<ProtoId<AntagPrototype>> AntagPreferences = new();

    [DataField("_traitPreferences")]
    public HashSet<ProtoId<TraitPrototype>> TraitPreferences = new();

    [DataField("_loadouts")]
    public Dictionary<string, RoleLoadout> Loadouts = new();

    [DataField]
    public string Name;

    [DataField]
    public string FlavorText;

    [DataField]
    public ProtoId<SpeciesPrototype> Species;

    [DataField]
    public int Age;

    [DataField]
    public Sex Sex;

    [DataField]
    public Gender Gender;

    [DataField]
    public HumanoidCharacterAppearanceV1 Appearance;

    [DataField]
    public SpawnPriorityPreference SpawnPriority;

    [DataField]
    public PreferenceUnavailableMode PreferenceUnavailable;

    /// <summary>
    /// Trauma - bark voice to use
    /// </summary>
    [DataField]
    public ProtoId<BarkPrototype> BarkVoice;

    public HumanoidCharacterProfile ToV2()
    {
        // Arcane-Edit-Start: normalize before loading old appearance and voice
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        var species = Species;
        if (string.IsNullOrEmpty(species.Id) || !prototypes.TryIndex(species, out var speciesPrototype))
        {
            species = HumanoidCharacterProfile.DefaultSpecies;
            speciesPrototype = prototypes.Index(species);
        }

        var sex = Enum.IsDefined(Sex) ? Sex : Sex.Unsexed;
        var voice = (int) sex < speciesPrototype.DefaultSoundsBySex.Length
            ? speciesPrototype.DefaultSoundsBySex[(int) sex]
            : HumanoidCharacterProfile.DefaultVoice;
        return new(Name, FlavorText, species, Age, sex, voice, Gender, Appearance.ToV2(species),
            SpawnPriority, JobPriorities, PreferenceUnavailable, AntagPreferences, TraitPreferences, Loadouts,
            BarkVoice, new());
        // Arcane-Edit-End
    }
}


[DataDefinition, Serializable]
public sealed partial class HumanoidCharacterAppearanceV1
{
    [DataField("hair")]
    public string HairStyleId;

    [DataField]
    public Color HairColor;

    [DataField("facialHair")]
    public string FacialHairStyleId;

    [DataField]
    public Color FacialHairColor;

    [DataField]
    public Color EyeColor;

    [DataField]
    public Color SkinColor;

    [DataField]
    public List<Marking> Markings = new();

    public HumanoidCharacterAppearance ToV2(ProtoId<SpeciesPrototype> species)
    {
        var markingManager = IoCManager.Resolve<MarkingManager>();

        var incomingMarkings = Markings.ShallowClone();
        if (!string.IsNullOrEmpty(HairStyleId)) // Arcane-Edit
            incomingMarkings.Add(new(LegacyHairStyleIds.ToCurrent(HairStyleId), new List<Color>() { HairColor })); // Arcane-Edit: legacy scalar hair ID > current marking ID
        if (!string.IsNullOrEmpty(FacialHairStyleId)) // Arcane-Edit
            incomingMarkings.Add(new(FacialHairStyleId, new List<Color>() { FacialHairColor }));

        return new HumanoidCharacterAppearance(EyeColor, SkinColor, markingManager.ConvertMarkings(incomingMarkings, species));
    }
}
