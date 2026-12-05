// Arcane-Start
using Robust.Shared.Map;

namespace Content.Shared.Hands;

/// <summary>Raised on an item after successful deliberate placement, at its final coordinates.</summary>
[ByRefEvent]
public record struct DeliberateItemPlacementEvent(EntityUid User, EntityCoordinates Initial, bool AnimateUser = false);
// Arcane-End
