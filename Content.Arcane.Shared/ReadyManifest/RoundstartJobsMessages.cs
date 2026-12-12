using Content.Shared.Eui;
using Content.Shared.Roles;

namespace Content.Arcane.Shared.ReadyManifest;

/// <summary>
/// Connection and readiness state visible only to the roster administrator.
/// </summary>
[Serializable, NetSerializable]
public enum RosterPlayerStatus : byte
{
    Offline,
    NotReady,
    Ready,
}

/// <summary>
/// A lobby participant or an existing reservation whose player has disconnected.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct RosterPlayer(NetUserId User, string Name, RosterPlayerStatus Status, ProtoId<JobPrototype>? Job, bool Pending = false);

/// <summary>
/// The administrator's live roster and the jobs available for selection.
/// </summary>
[Serializable, NetSerializable]
public sealed class RoundstartJobsState(RosterPlayer[] players, ProtoId<JobPrototype>[] jobs, RosterLockReason lockReason = RosterLockReason.None) : EuiStateBase
{
    public readonly RosterPlayer[] Players = players;
    public readonly ProtoId<JobPrototype>[] Jobs = jobs;
    public readonly RosterLockReason LockReason = lockReason;
}

/// <summary>
/// Explains why the administrator can read the roster window but cannot make changes.
/// </summary>
[Serializable, NetSerializable]
public enum RosterLockReason : byte
{
    None,
    RoundInProgress,
    LobbyDisabled,
}

/// <summary>
/// Assigns, changes or removes a roster entry. Null means removal.
/// </summary>
[Serializable, NetSerializable]
public sealed class SetRoundstartJobMessage(NetUserId user, ProtoId<JobPrototype>? job) : EuiMessageBase
{
    public readonly NetUserId User = user;
    public readonly ProtoId<JobPrototype>? Job = job;
}

/// <summary>
/// Opens the admin roster from the existing lobby manifest.
/// </summary>
[Serializable, NetSerializable]
public sealed class OpenRoundstartJobsMessage : EuiMessageBase;

/// <summary>
/// The private offer shown to its recipient only.
/// </summary>
[Serializable, NetSerializable]
public sealed class RoundstartJobOfferState(ProtoId<JobPrototype> job, string adminName, TimeSpan remaining) : EuiStateBase
{
    public readonly ProtoId<JobPrototype> Job = job;
    public readonly string AdminName = adminName;
    public readonly TimeSpan Remaining = remaining;
}

/// <summary>
/// Answers the offer bound to this EUI.
/// </summary>
[Serializable, NetSerializable]
public sealed class RoundstartJobOfferDecision(bool accept) : EuiMessageBase
{
    public readonly bool Accept = accept;
}
