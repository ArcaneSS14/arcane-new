using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.Chemistry;

/// <summary>
/// Identifies the wall-mounted chemical calculator's interface.
/// </summary>
[Serializable, NetSerializable]
public enum NanoChemUiKey : byte
{
    Key,
}

/// <summary>
/// Server-selected products and synthesis reactions available on this planner.
/// </summary>
[Serializable, NetSerializable]
public sealed class NanoChemUiState(
    ProtoId<NanoChemCatalogPrototype> catalog,
    bool showRestricted,
    ProtoId<ReagentPrototype>[] allowedReagents,
    ProtoId<ReactionPrototype>[] allowedReactions,
    NanoChemWorkspace workspace, NanoChemSettings settings, bool canEditSettings)
    : BoundUserInterfaceState
{
    public readonly ProtoId<NanoChemCatalogPrototype> Catalog = catalog;
    public readonly bool ShowRestricted = showRestricted;
    public readonly ProtoId<ReagentPrototype>[] AllowedReagents = allowedReagents;
    public readonly ProtoId<ReactionPrototype>[] AllowedReactions = allowedReactions;
    public readonly NanoChemWorkspace Workspace = workspace;
    public readonly NanoChemSettings Settings = settings;
    public readonly bool CanEditSettings = canEditSettings;
}
