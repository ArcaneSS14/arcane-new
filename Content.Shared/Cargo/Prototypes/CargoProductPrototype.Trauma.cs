using Content.Shared.AlertLevel;
using Robust.Shared.Prototypes;
using Content.Shared.Access; // Arcane

namespace Content.Shared.Cargo.Prototypes;

public sealed partial class CargoProductPrototype
{
    /// <summary>
    /// The cooldown before this product can be bought again.
    /// </summary>
    [DataField]
    public TimeSpan Cooldown = TimeSpan.Zero;

    /// <summary>
    /// If non-null, the station must be in one of these alert levels for this product to be bought.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<AlertLevelPrototype>>? RequiredAlerts;

    // Arcane-Start
    /// <summary>
    /// Any one of these access tags bypasses the required alert level. If null or empty, there is no bypass.
    /// Account approval access is still required.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<AccessLevelPrototype>>? AlertBypassAccess;
    // Arcane-End
}
