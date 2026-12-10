using Content.Shared.Damage;

namespace Content.Arcane.Common.Medical.HealthAnalyzer;

/// <summary>
/// Collects patient diagnostics without exposing the analyzer's UI controls.
/// </summary>
[ByRefEvent]
public struct HealthAnalyzerPopulateEvent(EntityUid? part = null, bool includeWounds = true)
{
    public HealthAnalyzerPopulateEvent() : this(null) { }

    public readonly EntityUid? Part = part;
    public readonly bool IncludeWounds = includeWounds;
    /// <summary>
    /// Damage for display, taking the larger of raw damage and wounds per part and damage type.
    /// </summary>
    public DamageSpecifier? DiagnosticDamage;

    /// <summary>
    /// Diagnostic damage of the entire patient, independent of the selected part.
    /// </summary>
    public DamageSpecifier? BodyDiagnosticDamage;

    /// <summary>
    /// Optional per-part results from the same scan that produces <see cref="BodyDiagnosticDamage"/>.
    /// Supply an empty dictionary when a caller needs the full breakdown.
    /// </summary>
    public Dictionary<EntityUid, DamageSpecifier>? PartDiagnosticDamage { get; init; }
    public string? Pulse;
    public readonly List<string> Conditions = new();
}
