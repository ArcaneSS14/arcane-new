using System.Linq;
using Robust.Client.Placement;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Arcane.Client.Administration.DropPods;

public sealed class AdminDropPodPlacementHijack : PlacementHijack
{
    private readonly EntityPrototype _prototype;
    private readonly AdminDropPodSpawnSystem _spawn;
    private readonly SpriteSystem _sprites;

    public PlacementInformation DirectPlacement { get; }

    public AdminDropPodPlacementHijack(EntityPrototype prototype, PlacementInformation directPlacement)
    {
        _prototype = prototype;
        DirectPlacement = directPlacement;
        var entities = IoCManager.Resolve<IEntityManager>();
        _spawn = entities.System<AdminDropPodSpawnSystem>();
        _sprites = entities.System<SpriteSystem>();
    }

    public override void StartHijack(PlacementSystem manager)
    {
        base.StartHijack(manager);
        manager.CurrentPrototype = _prototype;
        manager.PreparePlacementTexList(_sprites.GetPrototypeTextures(_prototype, out var noRot).ToList(), noRot, _prototype);
    }

    public override bool HijackPlacementRequest(EntityCoordinates coordinates)
    {
        _spawn.RequestDelivery(_prototype.ID, coordinates, Manager.Direction);
        return true;
    }
}
