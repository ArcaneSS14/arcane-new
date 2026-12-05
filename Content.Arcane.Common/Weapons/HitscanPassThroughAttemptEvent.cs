namespace Content.Arcane.Common.Weapons;

/// <summary>
/// Raised on the entity a hitscan is about to hit, before any reflection.
/// Setting <see cref="PassThrough"/> makes the same shot carry on as if the entity wasn't there.
/// Passing through does not depend on the ray having a reflection component or any reflections left.
/// </summary>
[ByRefEvent]
public record struct HitscanPassThroughAttemptEvent(EntityUid? Shooter, bool PassThrough = false);
