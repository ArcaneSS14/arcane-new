// Arcane-Start
namespace Content.Shared.Storage;

/// <summary>Successful player action; cosmetic consumers must opt in on the storage entity.</summary>
[ByRefEvent]
public record struct StorageVisualFeedbackEvent(EntityUid User, bool Removing = false, bool Opening = false, bool AnimateUser = false);

/// <summary>Allows presentation owners to suppress flight before allocating its network payload.</summary>
[ByRefEvent]
public record struct StorageInsertionAnimationAttemptEvent(bool Cancelled = false);

// Arcane-End
