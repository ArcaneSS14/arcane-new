using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.Administration.Outfits;

/// <summary>
/// A selectable effect from a registered job preset. This protocol never accepts a component type.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct OutfitJobEffect(OutfitJobEffectKind Kind, EntProtoId Prototype)
{
    public const int MaxSelection = 16;
}

[Serializable, NetSerializable]
public enum OutfitJobEffectKind : byte
{
    Implant,
    Status,
}
