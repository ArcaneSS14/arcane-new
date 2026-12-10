using Content.Shared.Eui;
using Content.Shared.Hands.Components;
using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.Administration.Outfits;

/// <summary>
/// A target's hand, which is not part of the static inventory template.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct OutfitHandSlot(string Id, HandLocation Location);

/// <summary>
/// An explicit replacement for a single equipment or hand slot.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct OutfitItemSelection(string Slot, string Prototype, bool Hand);

/// <summary>
/// Requests are scoped to the target of an open admin outfit EUI.
/// </summary>
public static class OutfitEditorMessage
{
    [Serializable, NetSerializable]
    public sealed class Preset(string prototype, bool applySpecial) : EuiMessageBase
    {
        public readonly string Prototype = prototype;
        public readonly bool ApplySpecial = applySpecial;
    }

    [Serializable, NetSerializable]
    public sealed class Custom(OutfitItemSelection[] items) : EuiMessageBase
    {
        public readonly OutfitItemSelection[] Items = items;
    }

    [Serializable, NetSerializable]
    public sealed class Rejected(bool partial) : EuiMessageBase
    {
        public readonly bool Partial = partial;
    }
}
