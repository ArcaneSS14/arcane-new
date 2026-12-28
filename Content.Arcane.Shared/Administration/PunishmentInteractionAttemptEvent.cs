namespace Content.Arcane.Shared.Administration;

/// <summary>
/// Extends the hard-restriction interaction check with server-owned item categories.
/// </summary>
[ByRefEvent]
public struct PunishmentInteractionAttemptEvent(EntityUid target)
{
    public readonly EntityUid Target = target;
    public bool Cancelled;
}
