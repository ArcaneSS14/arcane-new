using Robust.Shared.Map;

namespace Content.Shared.Hands;

/// <summary>
/// Raised after deliberate placement; carries the item's position before the action.
/// </summary>
[ByRefEvent]
public record struct DeliberateItemPlacementEvent(EntityUid User, EntityCoordinates Initial, bool AnimateUser = false);
