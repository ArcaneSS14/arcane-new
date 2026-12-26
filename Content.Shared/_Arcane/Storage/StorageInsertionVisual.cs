using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.Storage;

[Serializable, NetSerializable]
public readonly record struct StorageInsertionVisual(NetEntity Item, NetCoordinates Origin, Angle Rotation, int? StackCount);
