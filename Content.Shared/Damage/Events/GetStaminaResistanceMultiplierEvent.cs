using Content.Shared.Inventory;

namespace Content.Shared.Damage.Events;

/// <summary>
/// Queries innate and worn stamina resistance without applying damage or triggering damage handlers.
/// This does not include global or situational stamina damage modifiers.
/// </summary>
[ByRefEvent]
public record struct GetStaminaResistanceMultiplierEvent(float Multiplier) : IInventoryRelayEvent
{
    SlotFlags IInventoryRelayEvent.TargetSlots => ~SlotFlags.POCKET;
}
