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

    // Arcane-Start
    public static SlotFlags GetBlockedSlots(SlotBlockComponent block, bool isWearer) =>
        isWearer ? block.Slots & ~block.SelfAccessibleSlots : block.Slots;
    // Arcane-End

    private void OnEquipAttempt(Entity<SlotBlockComponent> ent, ref InventoryRelayedEvent<IsEquippingTargetAttemptEvent> args)
    {
        if (args.Args.Cancelled || (args.Args.SlotFlags & GetBlockedSlots(ent.Comp, args.Args.User == args.Args.EquipTarget)) == 0) // Arcane-Edit: cover mask > actor-specific cover mask
            return;

        if (HasComp<BypassInteractionChecksComponent>(args.Args.User)) // Arcane: admin ghosts reach blocked slots
            return;

        args.Args.Reason = Loc.GetString("slot-block-component-blocked", ("item", ent.Owner)); // Arcane-Edit: ent > ent.Owner
        args.Args.ReasonLocalized = true; // Arcane
        args.Args.Cancel();
    }

    private void OnUnequipAttempt(Entity<SlotBlockComponent> ent, ref InventoryRelayedEvent<IsUnequippingTargetAttemptEvent> args)
    {
        if (args.Args.Cancelled || (args.Args.SlotFlags & GetBlockedSlots(ent.Comp, args.Args.User == args.Args.UnEquipTarget)) == 0) // Arcane-Edit: cover mask > actor-specific cover mask
            return;

        if (HasComp<BypassInteractionChecksComponent>(args.Args.User)) // Arcane: admin ghosts reach blocked slots
            return;

        args.Args.Reason = Loc.GetString("slot-block-component-blocked", ("item", ent.Owner)); // Arcane-Edit: ent > ent.Owner
        args.Args.ReasonLocalized = true; // Arcane
        args.Args.Cancel();
    }
}
