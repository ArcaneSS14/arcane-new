using Content.Shared.Eui;
using Content.Shared.Roles;

namespace Content.Arcane.Shared.ReadyManifest;

/// <summary>
/// Sent by a lobby client to open the ready manifest.
/// </summary>
[Serializable, NetSerializable]
public sealed class RequestReadyManifestMessage : EntityEventArgs;

/// <summary>
/// Ready player preferences, public reservation counts, and the viewer's own assignment.
/// </summary>
[Serializable, NetSerializable]
public sealed class ReadyManifestEuiState(
    Dictionary<ProtoId<JobPrototype>, List<string>> jobCharacters,
    Dictionary<ProtoId<JobPrototype>, int> reservations,
    ProtoId<JobPrototype>? ownJob,
    bool canManage) : EuiStateBase
{
    public readonly Dictionary<ProtoId<JobPrototype>, List<string>> JobCharacters = jobCharacters;
    public readonly Dictionary<ProtoId<JobPrototype>, int> Reservations = reservations;
    public readonly ProtoId<JobPrototype>? OwnJob = ownJob;
    public readonly bool CanManage = canManage;
}
