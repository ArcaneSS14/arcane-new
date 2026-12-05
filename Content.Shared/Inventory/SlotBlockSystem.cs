using Content.Shared.Inventory.Events;
using Content.Shared.Interaction.Components; // Arcane

namespace Content.Shared.Inventory;

/// <summary>
/// Handles prevention of items being unequipped and equipped from slots that are blocked by <see cref="SlotBlockComponent"/>.
/// </summary>
public sealed partial class SlotBlockSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SlotBlockComponent, InventoryRelayedEvent<IsEquippingTargetAttemptEvent>>(OnEquipAttempt);
        SubscribeLocalEvent<SlotBlockComponent, InventoryRelayedEvent<IsUnequippingTargetAttemptEvent>>(OnUnequipAttempt);
    }

    private void OnEquipAttempt(Entity<SlotBlockComponent> ent, ref InventoryRelayedEvent<IsEquippingTargetAttemptEvent> args)
    {
        if (args.Args.Cancelled || (args.Args.SlotFlags & ent.Comp.Slots) == 0)
            return;

        if (HasComp<BypassInteractionChecksComponent>(args.Args.User)) // Arcane: admin ghosts reach blocked slots
            return;

        args.Args.Reason = Loc.GetString("slot-block-component-blocked", ("item", ent.Owner)); // Arcane-Edit: Entity wrapper > EntityUid
        args.Args.Cancel();
    }

    private void OnUnequipAttempt(Entity<SlotBlockComponent> ent, ref InventoryRelayedEvent<IsUnequippingTargetAttemptEvent> args)
    {
        if (args.Args.Cancelled || (args.Args.SlotFlags & ent.Comp.Slots) == 0)
            return;

        if (HasComp<BypassInteractionChecksComponent>(args.Args.User)) // Arcane: admin ghosts reach blocked slots
            return;

        args.Args.Reason = Loc.GetString("slot-block-component-blocked", ("item", ent.Owner)); // Arcane-Edit: Entity wrapper > EntityUid
        args.Args.Cancel();
    }
}
