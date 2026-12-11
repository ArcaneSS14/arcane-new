using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking.Events;

/// <summary>
/// Supplies explicit job requests to the normal round-start allocator.
/// Entries are evaluated in provider order and may fall back to ordinary allocation.
/// </summary>
public sealed class CollectRoundstartJobsEvent
{
    public readonly Dictionary<NetUserId, ProtoId<JobPrototype>> Jobs = new();
}

/// <summary>
/// The server has changed a lobby player's readiness.
/// </summary>
public sealed class LobbyReadinessChangedEvent;

/// <summary>
/// Reports allocation of an accepted pre-round reservation, including the ordinary fallback job.
/// </summary>
public sealed record RoundstartReservationResolvedEvent(NetUserId Player, ProtoId<JobPrototype>? Assigned, bool Honored);
