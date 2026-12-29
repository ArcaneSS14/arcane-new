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
    /// If non-null, any listed station alert satisfies the product restriction as an alternative to <see cref="RequiredAccess"/>. <!-- Arcane-Edit: Mandatory alert > Alternative -->
    /// </summary>
    [DataField]
    public HashSet<ProtoId<AlertLevelPrototype>>? RequiredAlerts;

    // Arcane-Start
    /// <summary>
    /// Any listed access tag satisfies the product restriction instead of a matching station alert.
    /// Null means no access alternative; an empty set matches no access. Account approval access remains separate.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<AccessLevelPrototype>>? RequiredAccess;
    // Arcane-End
}
