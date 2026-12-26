using Robust.Shared.Map;

namespace Content.Arcane.Shared.Administration.DropPods;

/// <summary>
/// Requests delivery of one entity from the admin spawn menu using a supply pod.
/// </summary>
[Serializable, NetSerializable]
public sealed class AdminDropPodSpawnRequestEvent(string prototype, NetCoordinates coordinates, Direction direction) : EntityEventArgs
{
    public readonly string Prototype = prototype;
    public readonly NetCoordinates Coordinates = coordinates;
    public readonly Direction Direction = direction;
}
