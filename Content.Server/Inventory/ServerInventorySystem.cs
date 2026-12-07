// <Trauma>
using Content.Trauma.Common.Inventory;
// </Trauma>
using Content.Shared.Explosion;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events; // Arcane

namespace Content.Server.Inventory
{
    public sealed partial class ServerInventorySystem : InventorySystem
    {
        public override void Initialize()
        {
            base.Initialize();

            SubscribeLocalEvent<InventoryComponent, BeforeExplodeEvent>(OnExploded);
        }

        private void OnExploded(Entity<InventoryComponent> ent, ref BeforeExplodeEvent args)
        {
            // explode each item in their inventory too
            var slots = new InventorySlotEnumerator(ent);
            while (slots.MoveNext(out var slot))
            {
                if (slot.ContainedEntity != null)
                    args.Contents.Add(slot.ContainedEntity.Value);
            }
        }

        public void TransferEntityInventories(Entity<InventoryComponent?> source, Entity<InventoryComponent?> target)
        {
            if (!Resolve(source.Owner, ref source.Comp, false) || !Resolve(target.Owner, ref target.Comp, false)) // Trauma - don't log missing
                return;

            // Arcane-Start: Retract linked equipment before capturing the transferable items.
            var starting = new InventoryTransferStartingEvent(target);
            RaiseLocalEvent(source, ref starting);
            // Arcane-End
            var enumerator = new InventorySlotEnumerator(source.Comp);
            // <Trauma>
            _toTransfer.Clear();
            while (enumerator.NextItem(out var item, out var slot))
            {
                _toTransfer[item] = slot;
            }
            foreach (var (item, slot) in _toTransfer)
            {
                // Arcane-Start: another item may already have moved this slot.
                if (!TryGetSlotEntity(source, slot.Name, out var current, source.Comp) || current != item)
                    continue;
                // Arcane-End

                var ev = new InventoryItemTransferEvent(source, target, slot.Name);
                RaiseLocalEvent(item, ref ev);
                if (ev.Handled)
                    continue;
                // Arcane-Start: do not equip an item if source removal failed.
                if (!TryGetSlotEntity(source, slot.Name, out current, source.Comp) || current != item
                    || !TryUnequip(source, slot.Name, true, true, inventory: source.Comp, triggerHandContact: true))
                    continue;
                // Arcane-End
                TryEquip(target, item, slot.Name, true, true, inventory: target.Comp, triggerHandContact: true);
            }
            // </Trauma>
        }
    }
}
