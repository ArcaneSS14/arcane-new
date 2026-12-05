using Content.Arcane.Common.Vending;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.VendingMachines;
using Content.Shared.VendingMachines.Components;

namespace Content.Arcane.Server.Vending;

/// <summary>
/// Delivers purchased goods to reachable buyers, using hands when the product supports pickup.
/// </summary>
public sealed partial class VendingDeliverySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedVendingMachineSystem _vending = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VendingMachineComponent, VendingOrderAcceptedEvent>(OnOrderAccepted);
        SubscribeLocalEvent<VendingMachineComponent, VendingDispenseFinishedEvent>(OnDispenseFinished);
        SubscribeLocalEvent<VendingMachineEjectComponent, ComponentShutdown>(OnEjectShutdown);
    }

    private void OnOrderAccepted(Entity<VendingMachineComponent> ent, ref VendingOrderAcceptedEvent args)
    {
        if (args.Buyer is not { } buyer)
        {
            ClearRecipient(ent);
            return;
        }

        EnsureComp<PendingVendingDeliveryComponent>(ent).Buyer = buyer;
    }

    private void OnDispenseFinished(Entity<VendingMachineComponent> ent, ref VendingDispenseFinishedEvent args)
    {
        if (!TryComp<PendingVendingDeliveryComponent>(ent, out var pending))
            return;

        var buyer = pending.Buyer;
        ClearRecipient(ent);
        if (!args.AllowPickup || args.Item is not { } item || buyer is not { } user ||
            TerminatingOrDeleted(user) || TerminatingOrDeleted(item) ||
            !_blocker.CanInteract(user, ent) || !_interaction.InRangeAndAccessible(user, ent.Owner) ||
            !_vending.IsAuthorized(ent.Owner, user, ent.Comp))
            return;

        if (!HasComp<ItemComponent>(item))
        {
            _transform.DropNextTo(item, user);
            return;
        }

        // The buyer did not predict this server-created item, so they also need the pickup effect.
        _hands.TryPickupAnyHand(user, item, animateUser: true);
    }

    private void OnEjectShutdown(Entity<VendingMachineEjectComponent> ent, ref ComponentShutdown args)
    {
        ClearRecipient(ent);
    }

    private void ClearRecipient(EntityUid uid)
    {
        if (!TryComp<PendingVendingDeliveryComponent>(uid, out var pending))
            return;

        pending.Buyer = null;
        RemCompDeferred<PendingVendingDeliveryComponent>(uid);
    }
}
