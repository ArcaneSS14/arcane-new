using Content.Shared.Eui;
using Content.Shared.Roles;

namespace Content.Arcane.Shared.ReadyManifest;

/// <summary>
/// Sent by a lobby client to open the ready manifest.
/// </summary>
[Serializable, NetSerializable]
public sealed class RequestReadyManifestMessage : EntityEventArgs;

/// <summary>
/// A ready character's public name and whether it has priority for this job.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct ReadyManifestCharacter(string Name, bool Reserved);

/// <summary>
/// Public ready players by job and the viewer's own assignment.
/// </summary>
[Serializable, NetSerializable]
public sealed class ReadyManifestEuiState(
    Dictionary<ProtoId<JobPrototype>, List<ReadyManifestCharacter>> jobCharacters,
    ProtoId<JobPrototype>? ownJob,
    bool canManage) : EuiStateBase
{
    public readonly Dictionary<ProtoId<JobPrototype>, List<ReadyManifestCharacter>> JobCharacters = jobCharacters;
    public readonly ProtoId<JobPrototype>? OwnJob = ownJob;
    public readonly bool CanManage = canManage;
}
