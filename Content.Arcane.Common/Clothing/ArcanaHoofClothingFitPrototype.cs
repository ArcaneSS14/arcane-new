using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Arcane.Common.Clothing;

/// <summary>
/// Clothing artwork checked for the Arcana hoof fit. The client still verifies the actual layers before applying it.
/// </summary>
[Prototype]
public sealed partial class ArcanaHoofClothingFitPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = string.Empty;

    [DataField(required: true)]
    public List<ArcanaHoofClothingFit> Fits = [];
}

[DataDefinition]
public sealed partial class ArcanaHoofClothingFit
{
    [DataField(required: true)]
    public string Slot = string.Empty;

    [DataField(required: true)]
    public HashSet<EntProtoId> Items = [];

    [DataField(required: true)]
    public string Rsi = string.Empty;

    [DataField(required: true)]
    public string MainState = string.Empty;

    [DataField]
    public string? SoleState;

    [DataField]
    public string? MapRsi;

    [DataField]
    public string? MapState;

    [DataField]
    public int Size = 32;
}
