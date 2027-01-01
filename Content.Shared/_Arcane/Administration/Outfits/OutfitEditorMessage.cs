using Content.Shared.Access;
using Content.Shared.Eui;
using Content.Shared.Hands.Components;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.Administration.Outfits;

/// <summary>
/// A target's natural hand or an equipment hand named by its provider slot and local hand name.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct OutfitHandSlot(string Id, HandLocation Location, bool EquipmentProvided = false);

/// <summary>
/// An explicit replacement for a single equipment or hand slot. Equipment hand IDs are independent of entity IDs.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct OutfitItemSelection(string Slot, string Prototype, bool Hand,
    string? CustomName = null, string? Disguise = null);

/// <summary>
/// A draft for the card inside the selected PDA, bound to its prototype and, for worn PDAs, the original card.
/// </summary>
[Serializable, NetSerializable]
public sealed record OutfitPdaCard(string Pda, NetEntity? LiveCard, string FullName, string JobTitle,
    ProtoId<JobPrototype>? Job, ProtoId<AccessLevelPrototype>[] Access, bool UseCharacterName = false,
    ProtoId<JobIconPrototype>? Icon = null, bool UseJobTitle = false, uint LiveRevision = 0, LocId? JobTitleKey = null);

/// <summary>
/// A specific rejection before any equipment is replaced.
/// </summary>
[Serializable, NetSerializable]
public enum OutfitEditorError : byte
{
    CardNameTooLong,
    StaleCard,
}

/// <summary>
/// Requests are scoped to the target of an open admin outfit EUI.
/// </summary>
public static class OutfitEditorMessage
{
    [Serializable, NetSerializable]
    public sealed class Preset(string prototype, bool applySpecial, OutfitItemSelection[] overrides, OutfitPdaCard? card = null,
        OutfitJobEffect[]? effects = null, bool dropReplacedEquipment = false, bool ignoreLoadout = false) : EuiMessageBase
    {
        public readonly string Prototype = prototype;
        public readonly bool ApplySpecial = applySpecial;
        public readonly OutfitItemSelection[] Overrides = overrides;
        public readonly OutfitPdaCard? Card = card;
        public readonly OutfitJobEffect[]? Effects = effects;
        public readonly bool DropReplacedEquipment = dropReplacedEquipment;
        public readonly bool IgnoreLoadout = ignoreLoadout;
    }

    [Serializable, NetSerializable]
    public sealed class Custom(OutfitItemSelection[] items, OutfitPdaCard? card = null, OutfitJobEffect[]? effects = null,
        bool dropReplacedEquipment = false) : EuiMessageBase
    {
        public readonly OutfitItemSelection[] Items = items;
        public readonly bool DropReplacedEquipment = dropReplacedEquipment;
        public readonly OutfitPdaCard? Card = card;
        public readonly OutfitJobEffect[]? Effects = effects;
    }

    [Serializable, NetSerializable]
    public sealed class PreviewRequest(uint requestId, string prototype, bool ignoreLoadout) : EuiMessageBase
    {
        public readonly uint RequestId = requestId;
        public readonly string Prototype = prototype;
        public readonly bool IgnoreLoadout = ignoreLoadout;
    }

    /// <summary>
    /// Visible equipment slots and ordered hand items only; null equipment means an unavailable preset.
    /// </summary>
    [Serializable, NetSerializable]
    public sealed class PreviewData(uint requestId, Dictionary<string, EntProtoId>? equipment, EntProtoId[] inhand) : EuiMessageBase
    {
        public readonly uint RequestId = requestId;
        public readonly Dictionary<string, EntProtoId>? Equipment = equipment;
        public readonly EntProtoId[] Inhand = inhand;
    }

    [Serializable, NetSerializable]
    public sealed class InspectCard(uint requestId, string pda, bool worn) : EuiMessageBase
    {
        public readonly uint RequestId = requestId;
        public readonly string Pda = pda;
        public readonly bool Worn = worn;
    }

    [Serializable, NetSerializable]
    public sealed class CardData(uint requestId, OutfitPdaCard? card) : EuiMessageBase
    {
        public readonly uint RequestId = requestId;
        public readonly OutfitPdaCard? Card = card;
    }

    [Serializable, NetSerializable]
    public sealed class Rejected(bool partial, OutfitEditorError? error = null, OutfitPdaCard? currentCard = null) : EuiMessageBase
    {
        public readonly bool Partial = partial;
        public readonly OutfitEditorError? Error = error;
        public readonly OutfitPdaCard? CurrentCard = currentCard;
    }
}
