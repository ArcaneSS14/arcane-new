using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Arcane.Common.ItemAnimations;

/// <summary>
/// A successful material transfer, before its source is deleted.
/// </summary>
[ByRefEvent]
public readonly record struct MaterialInsertionVisualEvent(EntityUid Receiver, EntityUid Item, EntityUid User);

/// <summary>
/// Carries the sprite data needed to animate material that the server has already consumed.
/// </summary>
[Serializable, NetSerializable]
public sealed class ConsumedMaterialAnimationEvent : EntityEventArgs
{
    public readonly NetEntity Receiver;
    public readonly EntProtoId Prototype;
    public readonly NetCoordinates Initial;
    public readonly Angle Rotation;
    public readonly AppearanceComponentState? Appearance;

    public ConsumedMaterialAnimationEvent(NetEntity receiver, EntProtoId prototype, NetCoordinates initial,
        Angle rotation, AppearanceComponentState? appearance)
    {
        Receiver = receiver;
        Prototype = prototype;
        Initial = initial;
        Rotation = rotation;
        Appearance = appearance;
    }
}
