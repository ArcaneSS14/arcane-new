using Robust.Shared.Map;

namespace Content.Arcane.Shared.ItemAnimations;

/// <summary>Transient presentation of a successful placement; never changes item ownership.</summary>
[Serializable, NetSerializable]
public sealed class ItemPlacementAnimationEvent(NetEntity item, NetCoordinates initial) : EntityEventArgs
{
    public readonly NetEntity Item = item;
    public readonly NetCoordinates Initial = initial;
}
