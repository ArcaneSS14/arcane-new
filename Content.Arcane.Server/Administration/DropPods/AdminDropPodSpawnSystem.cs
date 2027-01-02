using Content.Arcane.Shared.Administration.DropPods;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Shared.Map;
using Robust.Shared.Placement;
using Robust.Shared.Spawners;

namespace Content.Arcane.Server.Administration.DropPods;

public sealed partial class AdminDropPodSpawnSystem : EntitySystem
{
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private static readonly EntProtoId PodMarker = "SpawnSupplyEmpty";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<AdminDropPodSpawnRequestEvent>(OnSpawnRequest);
        SubscribeLocalEvent<AdminDropPodDeliveryComponent, TimedDespawnEvent>(OnDelivery);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundCleanup);
    }

    private void OnSpawnRequest(AdminDropPodSpawnRequestEvent request, EntitySessionEventArgs args)
    {
        var session = args.SenderSession;
        if (session.AttachedEntity is not { } actor || _admins.GetAdminData(session)?.CanAdminPlace() != true)
            return;

        var attempt = new PlacementRequestAttemptEvent(session, PlacementRequestType.PlaceEntities);
        RaiseLocalEvent(ref attempt);
        if (attempt.Cancelled ||
            request.Direction is not (Direction.North or Direction.East or Direction.South or Direction.West) ||
            string.IsNullOrEmpty(request.Prototype) ||
            !_prototypes.TryIndex<EntityPrototype>(request.Prototype, out var prototype) ||
            prototype.Abstract || prototype.HideSpawnMenu)
            return;

        var coordinates = GetCoordinates(request.Coordinates);
        if (!coordinates.IsValid(EntityManager) || _transform.GetMapId(coordinates) == MapId.Nullspace)
            return;

        var marker = SpawnAttachedTo(PodMarker, coordinates);
        var delivery = EnsureComp<AdminDropPodDeliveryComponent>(marker);
        delivery.Payload = prototype.ID;
        delivery.Direction = request.Direction;
        delivery.Requester = session.UserId;

        _adminLog.Add(LogType.Action, LogImpact.Medium,
            $"{ToPrettyString(actor):actor} requested a supply pod delivering {prototype.ID} at {coordinates}");
    }

    private void OnDelivery(Entity<AdminDropPodDeliveryComponent> marker, ref TimedDespawnEvent args)
    {
        if (marker.Comp.Payload is not { } prototype)
            return;

        // A timed marker is deleted after the event. Clear its payload before spawning to prevent repeat delivery.
        marker.Comp.Payload = null;
        var coordinates = Transform(marker).Coordinates;
        if (!coordinates.IsValid(EntityManager) || _transform.GetMapId(coordinates) == MapId.Nullspace ||
            !_prototypes.TryIndex<EntityPrototype>(prototype, out var payload) || payload.Abstract || payload.HideSpawnMenu)
            return;

        var entity = SpawnAttachedTo(prototype, coordinates, rotation: marker.Comp.Direction.ToAngle());
        RaiseLocalEvent(new PlacementEntityEvent([new(entity, coordinates)], PlacementEventAction.Create, marker.Comp.Requester));
    }

    private void OnRoundCleanup(RoundRestartCleanupEvent args)
    {
        var query = AllEntityQuery<AdminDropPodDeliveryComponent>();
        while (query.MoveNext(out var uid, out var delivery))
        {
            delivery.Payload = null;
            QueueDel(uid);
        }
    }
}
