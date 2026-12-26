using Content.Arcane.Shared.Administration.DropPods;
using Robust.Shared.Map;

namespace Content.Arcane.Client.Administration.DropPods;

public sealed partial class AdminDropPodSpawnSystem : EntitySystem
{
    public void RequestDelivery(string prototype, EntityCoordinates coordinates, Direction direction)
    {
        RaiseNetworkEvent(new AdminDropPodSpawnRequestEvent(prototype, GetNetCoordinates(coordinates), direction));
    }
}
