using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Client.ResourceManagement;

namespace Content.Arcane.Client.RoundIntro;

internal readonly record struct RoundIntroRoleVisual(
    Color BeamColor,
    Color TitleColor,
    Color GlowColor,
    ResPath? EmblemTexturePath = null,
    ProtoId<StatusIconPrototype>? EmblemStatusIcon = null,
    SpriteSpecifier.Rsi? EmblemRsi = null);

/// <summary>
///     Maps crew and antagonist prototype IDs to beam colors, contrast colors, and optional background emblems.
/// </summary>
internal static class RoundIntroTheme
{
    private static readonly ResPath SyndicateEmblemPath = new("/Textures/_Arcane/Interface/RoundIntro/syndicate_emblem.png");
    private static readonly ResPath JobIconsRsiPath = new("/Textures/Interface/Misc/job_icons.rsi");

    private static readonly Color RedBeam = Color.FromHex("#E62E2D");
    private static readonly Color RedTitle = Color.FromHex("#FFF3F3");
    private static readonly Color RedGlow = Color.FromHex("#DC2626");

    private static readonly Color NeutralBeam = Color.FromHex("#9AA3B2");
    private static readonly Color NeutralTitle = Color.FromHex("#F3F5F8");
    private static readonly Color NeutralGlow = Color.FromHex("#818B9B");

    internal static readonly RoundIntroRoleVisual Crew = new(
        Color.FromHex("#2B84FF"),
        Color.FromHex("#F2F7FF"),
        Color.FromHex("#1D6FFF"));

    internal static RoundIntroRoleVisual Resolve(ProtoId<AntagPrototype>? antagonist)
    {
        if (antagonist is not { } antagId)
            return Crew;

        return antagId.Id switch
        {
            "Traitor" or "TraitorSleeper" => new RoundIntroRoleVisual(
                RedBeam, RedTitle, RedGlow,
                EmblemTexturePath: SyndicateEmblemPath,
                EmblemStatusIcon: "SyndicateFaction"),

            "Spy" => new RoundIntroRoleVisual(RedBeam, RedTitle, RedGlow),

            "Thief" => new RoundIntroRoleVisual(
                Color.FromHex("#8E98A6"),
                Color.FromHex("#F4F6F9"),
                Color.FromHex("#7A8594")),

            "Heretic" => new RoundIntroRoleVisual(
                Color.FromHex("#2EC45A"),
                Color.FromHex("#F1FFF5"),
                Color.FromHex("#22B44E"),
                EmblemStatusIcon: "GhoulHereticMaster"),

            "Wizard" => new RoundIntroRoleVisual(
                Color.FromHex("#9A4DFF"),
                Color.FromHex("#F8F2FF"),
                Color.FromHex("#8A38F5"),
                EmblemStatusIcon: "WizardFaction"),

            "Apprentice" => new RoundIntroRoleVisual(
                Color.FromHex("#9A4DFF"),
                Color.FromHex("#F8F2FF"),
                Color.FromHex("#8A38F5"),
                EmblemStatusIcon: "ApprenticeFaction"),

            "Blob" => new RoundIntroRoleVisual(
                Color.FromHex("#ECC32E"),
                Color.FromHex("#FFFDF0"),
                Color.FromHex("#D9AE1C"),
                EmblemStatusIcon: "BlobFaction"),

            "Nukeops" or "NukeopsMedic" or "NukeopsCommander" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemTexturePath: SyndicateEmblemPath,
                EmblemStatusIcon: "SyndicateFaction"),

            "CosmicAntagCultist" or "CosmicAntagColossus" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemStatusIcon: "CosmicCultIcon"),

            "BloodCultist" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemStatusIcon: "BloodCultMember"),

            "Changeling" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemStatusIcon: "HivemindFaction"),

            "Shadowling" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemStatusIcon: "ShadowlingFaction"),

            "Thrall" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemStatusIcon: "ThrallFaction"),

            "HeadRev" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemStatusIcon: "HeadRevolutionaryFaction"),

            "Rev" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemStatusIcon: "RevolutionaryFaction"),

            "InitialInfected" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemStatusIcon: "InitialInfectedFaction"),

            "Zombie" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemStatusIcon: "ZombieFaction"),

            "SpaceNinja" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemRsi: new SpriteSpecifier.Rsi(JobIconsRsiPath, "Ninja")),

            "ParadoxClone" => new RoundIntroRoleVisual(
                NeutralBeam, NeutralTitle, NeutralGlow,
                EmblemRsi: new SpriteSpecifier.Rsi(JobIconsRsiPath, "ParadoxClone")),

            _ => new RoundIntroRoleVisual(NeutralBeam, NeutralTitle, NeutralGlow),
        };
    }

    internal static Texture? ResolveEmblemTexture(
        RoundIntroRoleVisual visual,
        IResourceCache resources,
        IPrototypeManager prototypes,
        SpriteSystem? sprites)
    {
        if (visual.EmblemTexturePath is { } path && resources.TryGetResource<TextureResource>(path, out var textureResource))
            return textureResource.Texture;

        if (sprites == null)
            return null;

        if (visual.EmblemStatusIcon is { } statusId && prototypes.TryIndex(statusId, out var statusIcon))
            return sprites.Frame0(statusIcon.Icon);

        if (visual.EmblemRsi is { } rsi)
            return sprites.Frame0(rsi);

        return null;
    }
}
