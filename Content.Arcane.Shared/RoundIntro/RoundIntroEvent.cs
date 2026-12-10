using Content.Shared.Roles;
using Robust.Shared.Enums;

namespace Content.Arcane.Shared.RoundIntro;

/// <summary>
///     The personal role card for one freshly spawned player. Only the recipient's own antagonist role is included.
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
    RoundIntroColleague[] colleagues) : EntityEventArgs
{
    public readonly NetEntity Entity = entity;
    public readonly string Name = name;
    public readonly ProtoId<JobPrototype>? Job = job;
    public readonly ProtoId<JobAlternateTitlePrototype>? AlternateTitle = alternateTitle;
    public readonly Gender? TitleGender = titleGender;
    public readonly ProtoId<AntagPrototype>? Antagonist = antagonist;
    public readonly string? Station = station;
    public readonly RoundIntroColleague[] Colleagues = colleagues;
}

[Serializable, NetSerializable]
public readonly record struct RoundIntroColleague(string Name, ProtoId<JobPrototype> Job);
