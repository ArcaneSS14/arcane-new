using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Server._Arcane.GameTicking.Events;

/// <summary>
/// Supplies eligible job requests to the round-start allocator in provider order.
/// </summary>
[ByRefEvent]
public record struct CollectRoundstartJobsEvent(Dictionary<NetUserId, ProtoId<JobPrototype>> Jobs, bool HasReservations = false);
