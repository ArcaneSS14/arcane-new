namespace Content.Shared.Weapons.Melee.Events;

/// <summary>
/// Raised on the target before the physical push from an ordinary disarm attempt.
/// Cancelling it prevents only the push, not other disarm effects.
/// </summary>
[ByRefEvent]
public record struct PhysicalShoveAttemptEvent(EntityUid User, bool Cancelled = false);
