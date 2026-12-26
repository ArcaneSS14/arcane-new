using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared.Containers.ItemSlots;

/// <summary>
/// Goobstation
/// A do-after event for inserting-removing from slots with a delay.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ItemSlotInteractionDoAfterEvent : DoAfterEvent
{
    /// <summary>
    ///     The name of the slot/container from which to insert or eject an item.
    /// </summary>
    public string SlotId;

    /// <summary>
    ///     Whether to attempt to insert an item into the slot, if there is not already one inside.
    /// </summary>
    public bool TryInsert;

    /// <summary>
    ///     Whether to attempt to eject the item from the slot, if it has one.
    /// </summary>
    public bool TryEject;

    // Arcane-Start
    /// <summary>
    /// Includes the actor in pickup feedback when the caller does not predict it.
    /// </summary>
    public bool AnimateUser;
    // Arcane-End

    public ItemSlotInteractionDoAfterEvent(string slotId, bool tryEject = true, bool tryInsert = true, bool animateUser = false) // Arcane-Edit: slot interaction > optional actor feedback
    {
        SlotId = slotId;
        TryEject = tryEject;
        TryInsert = tryInsert;
        AnimateUser = animateUser; // Arcane
    }

    public override DoAfterEvent Clone()
    {
        return new ItemSlotInteractionDoAfterEvent(SlotId, TryEject, TryInsert, AnimateUser); // Arcane-Edit: cloned interaction > retain actor feedback
    }
}
