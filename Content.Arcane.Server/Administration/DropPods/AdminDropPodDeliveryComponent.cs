namespace Content.Arcane.Server.Administration.DropPods;

/// <summary>
/// The pending payload exists only on the supply pod's timed marker, so deleting the marker cancels delivery.
/// </summary>
[RegisterComponent, Access(typeof(AdminDropPodSpawnSystem))]
public sealed partial class AdminDropPodDeliveryComponent : Component
{
    public EntProtoId? Payload;
    public Direction Direction;
    public NetUserId? Requester;
}
