using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.Chemistry;

[Serializable, NetSerializable]
public enum NanoChemTab : byte
{
    Catalog,
    Calculator,
    Synthesis,
    Favorites,
    Settings,
}

[Serializable, NetSerializable]
public readonly record struct NanoChemOrder(string Reagent, int Hundredths);

[Serializable, NetSerializable]
public readonly record struct NanoChemRoute(string Reagent, string Reaction);

[Serializable, NetSerializable]
public enum NanoChemToleranceUnit : byte
{
    Percent,
    Units,
}

/// <summary>
/// Server-validated dosing rules shared by operators of this terminal, not by other terminals.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct NanoChemSettings(byte Shortfall, byte Surplus, byte MinimumSavings, byte TransferCost,
    bool SecondVessel, bool AtLeastRequested, NanoChemToleranceUnit ToleranceUnit = NanoChemToleranceUnit.Percent)
{
    public static readonly NanoChemSettings Standard = new(5, 10, 2, 3, false, false);

    public const byte MaximumPercent = 30;
    public const byte MaximumUnits = 250;
    public byte ToleranceMaximum => ToleranceUnit == NanoChemToleranceUnit.Units ? MaximumUnits : MaximumPercent;

    public bool IsValid => Enum.IsDefined(ToleranceUnit) && Shortfall <= ToleranceMaximum && Surplus <= ToleranceMaximum
                           && MinimumSavings is >= 1 and <= 12 && TransferCost is >= 1 and <= 12;

    public decimal Allowance(decimal requested, byte value) => ToleranceUnit == NanoChemToleranceUnit.Units || value == 0
        ? value : Math.Max(1m, requested * value / 100m);
}

/// <summary>
/// The screen and working order retained on one physical terminal during the round.
/// </summary>
[Serializable, NetSerializable]
public sealed record NanoChemWorkspace(
    NanoChemTab Tab, string CatalogQuery, string? Group, int CatalogOffset, string? CatalogReagent,
    string? SynthesisReagent, string? Stage, bool Dispenser, bool ChemMaster, int Vessel,
    NanoChemOrder[] Orders, NanoChemRoute[] Routes, string[] Favorites)
{
    public const int MaximumOrders = 16;
    public const int MaximumHundredths = 1000000;
    public const int MaximumRoutes = 64;
    public const int MaximumFavorites = 256;
    public const int MaximumText = 80;
    public const int VesselCount = 4;
    public static readonly NanoChemWorkspace Empty = new(NanoChemTab.Catalog, "", null, 0,
        null, null, null, false, false, 0, [], [], []);
}

[Serializable, NetSerializable]
public sealed class NanoChemSaveWorkspaceMessage(NanoChemWorkspace workspace) : BoundUserInterfaceMessage
{
    public readonly NanoChemWorkspace Workspace = workspace;
}

[Serializable, NetSerializable]
public sealed class NanoChemSaveSettingsMessage(NanoChemSettings settings) : BoundUserInterfaceMessage
{
    public readonly NanoChemSettings Settings = settings;
}
