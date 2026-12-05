using Content.Shared.Hands.Components;
using Content.Shared.Item;
using Content.Shared.Storage;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Arcane.Shared.ItemAnimations;

public sealed partial class BagRustleSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BagRustleComponent, StorageVisualFeedbackEvent>(OnFeedback);
        SubscribeLocalEvent<ItemComponent, StorageInsertionAnimationAttemptEvent>(OnInsertionAttempt);
    }

    private void OnInsertionAttempt(Entity<ItemComponent> ent, ref StorageInsertionAnimationAttemptEvent args)
    {
        args.Cancelled |= OnPerson(ent) &&
            !(TryComp<BagRustleComponent>(ent, out var feedback) && feedback.AnimateCarriedInsertion);
    }

    private void OnFeedback(Entity<BagRustleComponent> ent, ref StorageVisualFeedbackEvent args)
    {
        if (!_timing.IsFirstTimePredicted)
            return;
        SendVisual(ent, args.User, new BagRustledEvent(GetNetEntity(ent), args.Removing, args.Opening), args.AnimateUser);
    }

    private void SendVisual<T>(EntityUid storage, EntityUid user, T ev, bool animateUser) where T : EntityEventArgs
    {
        // Predicted actions exclude the actor; server-only actions include them explicitly.
        if (_net.IsServer)
        {
            var filter = Filter.Pvs(storage);
            if (!animateUser)
                filter.RemoveWhereAttachedEntity(e => e == user);
            RaiseNetworkEvent(ev, filter);
        }
        else
            EntityManager.RaiseSharedEvent(ev, user);
    }

    /// <summary>
    /// Whether this storage is carried, including inside another carried container.
    /// </summary>
    public bool OnPerson(EntityUid uid)
    {
        // Walk the containment chain, including a bag nested in another bag.
        while (_containers.TryGetContainingContainer(uid, out var container))
        {
            uid = container.Owner;
            if (HasComp<HandsComponent>(uid))
                return true;
        }

        return false;
    }
}
