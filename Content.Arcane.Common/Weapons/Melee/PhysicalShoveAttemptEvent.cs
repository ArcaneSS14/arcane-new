namespace Content.Arcane.Common.Weapons.Melee;

/// <summary>
/// Raised on the target before the physical push from an ordinary disarm attempt.
/// Cancelling it prevents only the push, not other disarm effects.
/// </summary>
[ByRefEvent]
public record struct PhysicalShoveAttemptEvent(EntityUid User, bool Cancelled = false);
