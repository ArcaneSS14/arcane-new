// Arcane-Start
using System.Numerics;
using Robust.Client.Animations;
using Robust.Shared.Map;

namespace Content.Client.Animations;

/// <summary>Content-side customization of the existing temporary pickup sprite.</summary>
[ByRefEvent]
public record struct PickupAnimationProfileEvent(
    EntityCoordinates Initial,
    Vector2 Final,
    EntityUid? Storage,
    bool Inserting = false,
    bool FromInventory = false)
{
    public Animation? Animation;
    public int? DrawDepth;
    public bool Upright;
    public bool Suppress;
}
// Arcane-End
