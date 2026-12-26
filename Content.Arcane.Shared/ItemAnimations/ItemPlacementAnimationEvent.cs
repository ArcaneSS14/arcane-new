using Robust.Shared.Map;

namespace Content.Arcane.Shared.ItemAnimations;

/// <summary>
/// Notifies clients to animate the sprite after successful placement.
/// </summary>
[Serializable, NetSerializable]
public sealed class ItemPlacementAnimationEvent(NetEntity item, NetCoordinates initial) : EntityEventArgs
{
    public readonly NetEntity Item = item;
    public readonly NetCoordinates Initial = initial;
}
