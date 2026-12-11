using System.Globalization;
using System.Text;

namespace Content.Arcane.Shared.Chemistry;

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
/// The operator workspace retained on one physical terminal until the end of the round.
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
    public const int MaximumCatalogOffset = 4096;
    public const int MaximumStage = 4096;
    public const int VesselCount = 6;

    /// <summary>Checks that a query is bounded and does not contain invisible control or formatting characters.</summary>
    public static bool IsValidCatalogQuery(string? query)
    {
        if (query is not { Length: <= MaximumText })
            return false;

        foreach (var rune in query.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format)
                return false;
        }

        return true;
    }

    /// <summary>Resets an invalid search without invalidating the rest of the workspace.</summary>
    public static string SanitizeCatalogQuery(string? query)
        => IsValidCatalogQuery(query) ? query! : string.Empty;

    public static readonly NanoChemWorkspace Empty = new(NanoChemTab.Catalog, "", null, 0,
        null, null, null, false, false, 0, [], [], []);
}

/// <summary>
/// Sends an operator's discrete workspace changes. The session identifies the specific opening of the UI.
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoChemSaveWorkspaceMessage(uint session, NanoChemWorkspace workspace) : BoundUserInterfaceMessage
{
    public readonly uint Session = session;
    public readonly NanoChemWorkspace Workspace = workspace;
}

/// <summary>
/// Saves transient catalog navigation without repeating orders, routes and favorites.
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoChemSaveCatalogPositionMessage(uint session, string query, int offset, string? reagent)
    : BoundUserInterfaceMessage
{
    public readonly uint Session = session;
    public readonly string Query = query;
    public readonly int Offset = offset;
    public readonly string? Reagent = reagent;
}

/// <summary>
/// Requests a settings change under the current operator session and chemistry access.
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoChemSaveSettingsMessage(uint session, NanoChemSettings settings) : BoundUserInterfaceMessage
{
    public readonly uint Session = session;
    public readonly NanoChemSettings Settings = settings;
}

/// <summary>
/// A compact confirmation when a settings request does not change replicated state.
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoChemSettingsAcknowledgedMessage(uint session, NanoChemSettings settings, bool canEdit)
    : BoundUserInterfaceMessage
{
    public readonly uint Session = session;
    public readonly NanoChemSettings Settings = settings;
    public readonly bool CanEdit = canEdit;
}
