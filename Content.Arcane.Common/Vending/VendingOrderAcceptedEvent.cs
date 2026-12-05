namespace Content.Arcane.Common.Vending;

/// <summary>
/// Raised on a vending machine after an order passes validation and is queued.
/// </summary>
/// <param name="Buyer">The buyer, or null for a random or projectile dispense.</param>
[ByRefEvent]
public readonly record struct VendingOrderAcceptedEvent(EntityUid? Buyer);
