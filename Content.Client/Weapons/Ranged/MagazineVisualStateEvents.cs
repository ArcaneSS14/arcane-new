using Robust.Shared.GameObjects;

namespace Content.Client.Weapons.Ranged;

/// <summary>
/// Resolved visual profile for a magazine indicator. The mode distinguishes optional presentation variants.
/// </summary>
public readonly record struct MagazineVisualState(string Mode, string State, int Step, bool ZeroVisible);

/// <summary>
/// Allows other presentation systems to read the current magazine visual state without owning its calculation.
/// </summary>
[ByRefEvent]
public record struct GetMagazineVisualStateEvent(MagazineVisualState? State = null);

/// <summary>
/// Raised before the normal magazine layers update. An active presentation transition can temporarily handle the update.
/// </summary>
[ByRefEvent]
public record struct MagazineVisualUpdateEvent(MagazineVisualState State, bool Handled = false);
