using Content.Shared.Hands;
using Content.Shared.Item;
using Content.Shared.Stealth.Components;
using Content.Shared.Storage.Components;
using Content.Shared.Strip;
using Content.Shared.Throwing;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.ItemAnimations;

/// <summary>
/// Routes presentation only after the ordinary placement checks have succeeded.
/// </summary>
public sealed partial class ItemPlacementSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private ThievingSystem _thieving = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ItemComponent, DeliberateItemPlacementEvent>(OnPlaced);
    }

    private void OnPlaced(Entity<ItemComponent> ent, ref DeliberateItemPlacementEvent args)
    {
        if (!_timing.IsFirstTimePredicted || TerminatingOrDeleted(ent) || TerminatingOrDeleted(args.User) ||
            HasComp<ThrownItemComponent>(ent) || HasComp<EntityStorageComponent>(ent) ||
            _containers.IsEntityInContainer(ent) || _containers.IsEntityInContainer(args.User) ||
            _thieving.IsStealthy(args.User) ||
            (TryComp<StealthComponent>(args.User, out var stealth) && stealth.Enabled) ||
            (TryComp<StealthComponent>(ent, out var itemStealth) && itemStealth.Enabled) ||
            MetaData(ent).VisibilityMask != MetaData(args.User).VisibilityMask ||
            !args.Initial.IsValid(EntityManager))
            return;

        var start = _transform.ToMapCoordinates(args.Initial);
        var end = _transform.GetMapCoordinates(ent);
        if (start.MapId != end.MapId || Vector2.DistanceSquared(start.Position, end.Position) > 4f)
            return;

        var ev = new ItemPlacementAnimationEvent(GetNetEntity(ent), GetNetCoordinates(args.Initial));
        var user = args.User;
        if (_net.IsServer)
        {
            var filter = Filter.Pvs(ent);
            if (!args.AnimateUser)
                filter.RemoveWhereAttachedEntity(e => e == user);
            RaiseNetworkEvent(ev, filter);
        }
        else
            EntityManager.RaiseSharedEvent(ev, args.User);
    }
}
