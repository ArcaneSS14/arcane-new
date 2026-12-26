using Content.Shared.Examine;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.IdentityManagement;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects.Components.Localization;
using Robust.Shared.Prototypes;
using Content.Arcane.Common.Preferences; // Arcane

namespace Content.Shared.Humanoid;

public sealed partial class HumanoidProfileSystem : EntitySystem
{
    [Dependency] private GrammarSystem _grammar = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HumanoidProfileComponent, ExaminedEvent>(OnExamined);
    }

    public void ApplyProfileTo(Entity<HumanoidProfileComponent?> ent, HumanoidCharacterProfile profile)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        ent.Comp.Gender = profile.Gender;
        ent.Comp.Age = profile.Age;
        ent.Comp.Species = profile.Species;
        ent.Comp.Voice = profile.Voice;
        ent.Comp.Sex = profile.Sex;
        ent.Comp.Customization = profile.Customization; // Arcane
        Dirty(ent);
        // <Trauma>
        SetBarkVoice((ent, ent.Comp), profile.BarkVoice);
        SetKnowledgeProfile((ent, ent.Comp), profile.Knowledge);
        // </Trauma>
        ApplyGrowth((ent.Owner, ent.Comp), profile.Scale); // Arcane
        // Arcane-Start
        var arcaneEv = new HumanoidProfileAppliedEvent(profile);
        RaiseLocalEvent(ent, ref arcaneEv);
        // Arcane-End

        var voiceChanged = new VoiceChangedEvent(ent.Comp.Voice, profile.Voice);
        RaiseLocalEvent(ent, ref voiceChanged);

        if (TryComp<GrammarComponent>(ent, out var grammar))
        {
            _grammar.SetGender((ent, grammar), profile.Gender);
        }
    }

    private void OnExamined(Entity<HumanoidProfileComponent> ent, ref ExaminedEvent args)
    {
        var identity = Identity.Entity(ent, EntityManager);
        var species = CharacterCustomization.GetSpeciesLongName(GetSpeciesRepresentation(ent.Comp.Species), ent.Comp.Customization.CustomSpeciesName).ToLower(); // Arcane-Edit: GetSpeciesRepresentation(...) > with the custom species name
        var age = GetAgeRepresentation(ent.Comp.Species, ent.Comp.Age);

        // Arcane-Edit-Start: match the classic examine block and its position above hands
        var locale = args.Examiner == args.Examined
            ? "humanoid-appearance-component-examine-selfaware"
            : "humanoid-appearance-component-examine";
        args.PushText(Loc.GetString(locale, ("user", identity), ("age", age), ("species", species)), 100);
        // Arcane-Edit-End
    }

    /// <summary>
    /// Takes ID of the species prototype, returns UI-friendly name of the species.
    /// </summary>
    public string GetSpeciesRepresentation(ProtoId<SpeciesPrototype> species)
    {
        if (ProtoMan.TryIndex(species, out var speciesPrototype))
            return Loc.GetString(speciesPrototype.Name);

        Log.Error($"Tried to get representation of unknown species: {species}"); // Trauma - fix it being unformatted
        return Loc.GetString("humanoid-appearance-component-unknown-species");
    }

    /// <summary>
    /// Takes ID of the species prototype and an age, returns an approximate description
    /// </summary>
    public string GetAgeRepresentation(ProtoId<SpeciesPrototype> species, int age, bool localize) // Arcane-Edit: (species, age) > (species, age, localize)
    {
        if (!ProtoMan.TryIndex(species, out var speciesPrototype))
        {
            Log.Error("Tried to get age representation of species that couldn't be indexed: " + species);
            return localize ? Loc.GetString("identity-age-young") : "identity-age-young"; // Arcane-Edit: Loc.GetString("identity-age-young") > optionally return the localization key
        }

        if (age < speciesPrototype.YoungAge)
        {
            return localize ? Loc.GetString("identity-age-young") : "identity-age-young"; // Arcane-Edit: Loc.GetString("identity-age-young") > optionally return the localization key
        }

        if (age < speciesPrototype.OldAge)
        {
            return localize ? Loc.GetString("identity-age-middle-aged") : "identity-age-middle-aged"; // Arcane-Edit: Loc.GetString("identity-age-middle-aged") > optionally return the localization key
        }

        return localize ? Loc.GetString("identity-age-old") : "identity-age-old"; // Arcane-Edit: Loc.GetString("identity-age-old") > optionally return the localization key
    }

    // Arcane-Start: preserve the existing two-argument API
    public string GetAgeRepresentation(ProtoId<SpeciesPrototype> species, int age)
    {
        return GetAgeRepresentation(species, age, localize: true);
    }
    // Arcane-End
}
