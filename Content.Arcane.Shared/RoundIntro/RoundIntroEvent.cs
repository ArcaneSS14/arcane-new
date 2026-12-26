using Content.Arcane.Common.Preferences;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Enums;

namespace Content.Arcane.Shared.RoundIntro;

/// <summary>
///     The personal role card for one freshly spawned player. Only public visual fields of colleagues and the recipient's own antagonist role are included.
/// </summary>
[Serializable, NetSerializable]
public sealed class RoundIntroEvent(
    NetEntity entity,
    string name,
    ProtoId<JobPrototype>? job,
    ProtoId<JobAlternateTitlePrototype>? alternateTitle,
    Gender? titleGender,
    ProtoId<AntagPrototype>? antagonist,
    string? station,
    bool lateJoin,
    SoundSpecifier? revealSound,
    RoundIntroColleague[] colleagues,
    int extraColleagueCount) : EntityEventArgs
{
    public readonly NetEntity Entity = entity;
    public readonly string Name = name;
    public readonly ProtoId<JobPrototype>? Job = job;
    public readonly ProtoId<JobAlternateTitlePrototype>? AlternateTitle = alternateTitle;
    public readonly Gender? TitleGender = titleGender;
    public readonly ProtoId<AntagPrototype>? Antagonist = antagonist;
    public readonly string? Station = station;
    public readonly bool LateJoin = lateJoin;
    public readonly SoundSpecifier? RevealSound = revealSound;
    public readonly RoundIntroColleague[] Colleagues = colleagues;
    public readonly int ExtraColleagueCount = extraColleagueCount;
}

/// <summary>
///     Public visual appearance snapshot used to spawn a local colleague preview without network entities or private profile data.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct RoundIntroColleagueAppearance(
    ProtoId<SpeciesPrototype> Species,
    Sex Sex,
    HumanoidCharacterAppearance Appearance,
    float Scale,
    CharacterCustomization Customization);

/// <summary>
///     Public colleague entry shown in the roundstart intro lineup.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct RoundIntroColleague(
    string Name,
    ProtoId<JobPrototype> Job,
    RoundIntroColleagueAppearance Appearance);
