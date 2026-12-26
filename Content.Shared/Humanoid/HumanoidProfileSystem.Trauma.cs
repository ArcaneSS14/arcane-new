// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Barks;
using Content.Shared.Body;
using Content.Shared.DetailExaminable;
using Content.Shared.Preferences;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Common.Knowledge.Systems;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects.Components.Localization;
using Robust.Shared.Prototypes;
// Arcane-Start
using Content.Shared.Sprite;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
// Arcane-End

namespace Content.Shared.Humanoid;

/// <summary>
/// Trauma - barks stuff and "api" for humanoid
/// </summary>
public sealed partial class HumanoidProfileSystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private CommonKnowledgeSystem _knowledge = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    // Arcane-Start
    [Dependency] private SharedScaleVisualsSystem _scaleVisuals = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    // Arcane-End

    public static readonly ProtoId<BarkPrototype> DefaultBarkVoice = "Alto";

    public static readonly ProtoId<OrganCategoryPrototype> EyesCategory = "Eyes";
    public static readonly ProtoId<OrganCategoryPrototype> TorsoCategory = "Torso";

    /// <summary>
    /// Organ visual layers needed for eye and skin color.
    /// </summary>
    public static readonly HashSet<HumanoidVisualLayers> CoreLayers = new()
    {
        HumanoidVisualLayers.Eyes,
        HumanoidVisualLayers.Chest
    };

    // Arcane-Start: Apply visual and collision scale from the saved profile
    public void ApplyGrowth(Entity<HumanoidProfileComponent> ent, float scale)
    {
        var species = ProtoMan.Index(ent.Comp.Species);
        scale = float.IsFinite(scale) ? Math.Clamp(scale, species.MinScale, species.MaxScale) : species.DefaultScale;

        if (MathF.Abs(ent.Comp.Scale - scale) < 1e-4f)
            return;

        var ratio = float.IsFinite(ent.Comp.Scale) && ent.Comp.Scale > 0f ? scale / ent.Comp.Scale : scale;
        ent.Comp.Scale = scale;
        Dirty(ent);

        _scaleVisuals.SetSpriteScale(ent.Owner, _scaleVisuals.GetSpriteScale(ent.Owner) * ratio);
        SetOrganScale(ent.Owner, scale);

        if (!TryComp<FixturesComponent>(ent.Owner, out var fixtures))
            return;

        foreach (var (fixtureId, fixture) in fixtures.Fixtures)
        {
            if (fixture.Shape.Radius <= 0f)
                continue;

            _physics.SetRadius(ent.Owner, fixtureId, fixture, fixture.Shape, Math.Clamp(fixture.Shape.Radius * ratio, 0.01f, 0.49f), fixtures);
        }
    }

    public void SetGrowthVisualScale(EntityUid uid, System.Numerics.Vector2 scale)
    {
        _scaleVisuals.SetSpriteScale(uid, scale);
        SetOrganScale(uid, scale.X);
    }

    private void SetOrganScale(EntityUid uid, float scale)
    {
        if (!TryComp<BodyComponent>(uid, out var body))
            return;

        foreach (var organ in _body.EnumerateOrgans<VisualOrganComponent>((uid, body)))
        {
            _scaleVisuals.SetSpriteScale(organ.Owner, new System.Numerics.Vector2(scale, scale));
        }
    }
    // Arcane-End

    public void SetBarkVoice(Entity<HumanoidProfileComponent> ent, [ForbidLiteral] ProtoId<BarkPrototype>? barkvoiceId)
    {
        var voicePrototypeId = DefaultBarkVoice;
        var species = ent.Comp.Species;
        if (barkvoiceId != null &&
            ProtoMan.TryIndex(barkvoiceId, out var bark) &&
            bark.SpeciesWhitelist?.Contains(species) != false)
        {
            voicePrototypeId = barkvoiceId.Value;
        }
        else
        {
            // use first valid bark as a fallback
            foreach (var o in ProtoMan.EnumeratePrototypes<BarkPrototype>())
            {
                if (o.RoundStart && o.SpeciesWhitelist?.Contains(species) != false)
                {
                    voicePrototypeId = o.ID;
                    break;
                }
            }
        }

        var comp = EnsureComp<SpeechSynthesisComponent>(ent);
        comp.VoicePrototypeId = voicePrototypeId;
        Dirty(ent, comp);
        ent.Comp.BarkVoice = voicePrototypeId;
    }

    public void SetKnowledgeProfile(Entity<HumanoidProfileComponent> ent, KnowledgeProfile profile)
    {
        ent.Comp.Knowledge = profile;

        var parent = ProtoMan.Index(ent.Comp.Species).Knowledge;
        _knowledge.ApplyProfile(ent, parent, profile);
    }

    // god i love shitcode having 0 apis so i must write even more shitcode
    // Arcane-Start: Disguise restoration can capture the raw parts rather than the visible form.
    public HumanoidCharacterProfile? CreateProfile(Entity<HumanoidProfileComponent?> ent)
        => CreateProfile(ent, useDisplayedArcanaLegs: true);
    // Arcane-End

    public HumanoidCharacterProfile? CreateProfile(Entity<HumanoidProfileComponent?> ent, bool useDisplayedArcanaLegs) // Arcane-Edit: ent > ent, useDisplayedArcanaLegs
    {
        if (!Resolve(ent, ref ent.Comp) ||
            !_visualBody.TryGatherMarkingsData(ent.Owner, null, out var organs, out _, out var markings))
            return null;

        var flavortext = CompOrNull<DetailExaminableComponent>(ent)?.Content ?? string.Empty;
        // THANK YOU FOR NOT STORING THESE ANYWHERE!!!!!
        var eyeColor = GetEyeColor(organs) ?? Color.Black;
        var skinColor = GetSkinColor(organs) ?? Color.White; // curse of yakub
        var appearance = new HumanoidCharacterAppearance(eyeColor, skinColor, markings);
        // Arcane-Start: Editable profiles carry the two-form choice, not arbitrary graft shapes.
        if (useDisplayedArcanaLegs && ent.Comp.Species.Id == "Demon")
            _visualBody.CaptureArcanaLegAppearance(ent.Owner, appearance);
        // Arcane-End
        var profile = new HumanoidCharacterProfile( // Arcane-Edit: return directly > raise capture event first
            Name(ent),
            flavortext,
            ent.Comp.Species,
            ent.Comp.Age,
            ent.Comp.Sex,
            ent.Comp.Voice,
            ent.Comp.Gender,
            appearance,
            // not spawning player don't care about anything here
            default!,
            new(),
            default!,
            new(),
            new(),
            new(),
            ent.Comp.BarkVoice,
            new(ent.Comp.Knowledge))
            // Arcane-Start
            .WithScale(ent.Comp.Scale)
            .WithExtendedFlavor(CompOrNull<DetailExaminableComponent>(ent)?.Extended ?? new())
            .WithCustomization(ent.Comp.Customization.Clone());
        // Extensions capture live state that is not stored in HumanoidProfileComponent
        var capture = new HumanoidProfileCaptureEvent(profile);
        RaiseLocalEvent(ent, ref capture);
        return capture.Profile;
        // Arcane-End
    }

    /// <summary>
    /// Gets the eye color from a set of organ visual data, or null if it has no eyes.
    /// </summary>
    public Color? GetEyeColor(Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData>? organs)
        => organs?.TryGetValue(EyesCategory, out var eye) == true ? eye.EyeColor : null;

    /// <summary>
    /// Gets a mob's eye color by getting its organs first.
    /// Inefficient if you are doing other things that might need the organs dictionary.
    /// </summary>
    public Color? GetEyeColor(EntityUid mob)
        => GetEyeColor(GetOrgansData(mob));

    /// <summary>
    /// Gets the skin color from a set of organ visual data, or null if it has no torso. (Should never happen)
    /// </summary>
    public Color? GetSkinColor(Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData>? organs)
        => organs?.TryGetValue(TorsoCategory, out var torso) == true ? torso.SkinColor : null;

    /// <summary>
    /// Get the visual data you need for <see cref="GetEyeColor"/> and <see cref="GetSkinColor"/>.
    /// </summary>
    public Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData>? GetOrgansData(EntityUid mob)
    {
        _visualBody.TryGatherMarkingsData(mob, CoreLayers, out var organs, out _, out _);
        return organs;
    }

    public void SetEyeColor(EntityUid mob, Color color)
    {
        if (!TryComp<BodyComponent>(mob, out var body) ||
            _body.GetOrgan(mob, EyesCategory) is not {} eyes ||
            !TryComp<VisualOrganComponent>(eyes, out var visual) ||
            visual.Profile.EyeColor == color)
            return;

        // raise the event chuddery so it applies organcolor etc automatically
        var profile = visual.Profile;
        profile.EyeColor = color;
        var ev = new BodyRelayedEvent<ApplyOrganProfileDataEvent>((mob, body), new ApplyOrganProfileDataEvent(profile, null));
        RaiseLocalEvent(eyes, ref ev);
    }

    public void SetSkinColor(EntityUid mob, Color color, Color? eyeColor = null)
    {
        if (!TryComp<HumanoidProfileComponent>(mob, out var comp))
            return;

        _visualBody.ApplyProfile(mob, new()
        {
            Sex = comp.Sex,
            SkinColor = color,
            EyeColor = eyeColor ?? GetEyeColor(GetOrgansData(mob)) ?? Color.Black
        });
        // TODO: fix upstream thing for marking skin-matched colors
    }

    // REMOVED THE ENTIRE API AWARD!!!
    public void SetSex(Entity<HumanoidProfileComponent> ent, Sex sex)
    {
        var old = ent.Comp.Sex;
        if (old == sex)
            return;

        ent.Comp.Sex = sex;
        Dirty(ent);
    }

    public void SetGender(Entity<HumanoidProfileComponent> ent, Gender gender)
    {
        if (ent.Comp.Gender == gender)
            return;

        ent.Comp.Gender = gender;
        Dirty(ent);

        if (TryComp<GrammarComponent>(ent, out var grammar))
            _grammar.SetGender((ent, grammar), gender);
    }
}
