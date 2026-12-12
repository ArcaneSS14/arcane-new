using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._Arcane.GameTicking.Events;

/// <summary>
/// Reports the ready pool, planned reservations and final assignments after overflow allocation.
/// </summary>
[ByRefEvent]
public readonly record struct RoundstartReservationResolvedEvent(
    IReadOnlySet<NetUserId> ReadyPlayers,
    IReadOnlyDictionary<NetUserId, (ProtoId<JobPrototype>? Job, EntityUid Station)> Assignments,
    IReadOnlyDictionary<NetUserId, (ProtoId<JobPrototype> Job, EntityUid Station)>? Reservations);
