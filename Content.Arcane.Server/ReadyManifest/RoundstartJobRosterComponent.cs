using Content.Shared.Roles;

namespace Content.Arcane.Server.ReadyManifest;

/// <summary>
/// Reservations for the pending round, in order of assignment.
/// </summary>
[RegisterComponent]
public sealed partial class RoundstartJobRosterComponent : Component
{
    public long NextOrder;
    public readonly Dictionary<NetUserId, RoundstartJobReservation> Reservations = new();
}

/// <summary>
/// The name remains visible to staff while the account is offline.
/// </summary>
public readonly record struct RoundstartJobReservation(string Name, ProtoId<JobPrototype> Job, long Order, string AdminName, NetUserId AdminId);
