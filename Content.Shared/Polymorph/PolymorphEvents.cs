namespace Content.Shared.Polymorph;

/// <summary>
/// Raised locally on an entity when it polymorphs into another entity
/// </summary>
/// <param name="OldEntity">EntityUid of the entity before the polymorph</param>
/// <param name="NewEntity">EntityUid of the entity after the polymorph</param>
/// <param name="IsRevert">Whether this polymorph event was a revert back to the original entity</param>
[ByRefEvent]
public record struct PolymorphedEvent(EntityUid OldEntity, EntityUid NewEntity, bool IsRevert) // Arcane-Edit: positional record declaration ending in a semicolon > record declaration with a body
// Arcane-Start
{
    public bool TransferSubdermalImplants { get; init; } = true;
    public bool TransferMartialArts { get; init; } = true;
}
// Arcane-End
