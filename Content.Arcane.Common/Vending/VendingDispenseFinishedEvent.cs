namespace Content.Arcane.Common.Vending;

/// <summary>
/// Raised on a vending machine after spawning its queued item, before any projectile throw.
/// </summary>
/// <param name="Item">The spawned item, or null when the queue was empty.</param>
/// <param name="AllowPickup">Whether this is a normal, non-projectile dispense.</param>
[ByRefEvent]
public readonly record struct VendingDispenseFinishedEvent(EntityUid? Item, bool AllowPickup);
