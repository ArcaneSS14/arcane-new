using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.Chemistry;

/// <summary>
/// Identifies the wall-mounted chemical calculator's interface.
/// </summary>
[Serializable, NetSerializable]
public enum ChemCalculatorUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class ChemCalculatorUiState(ProtoId<ChemCalculatorCatalogPrototype> catalog, bool showRestricted)
    : BoundUserInterfaceState
{
    public readonly ProtoId<ChemCalculatorCatalogPrototype> Catalog = catalog;
    public readonly bool ShowRestricted = showRestricted;
}
