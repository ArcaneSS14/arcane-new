namespace Content.Arcane.Shared.Weapons.Ranged.Ricochet;

/// <summary>
/// Allows a projectile to use its hard bounce fixture for a limited number of wall contacts.
/// </summary>
[RegisterComponent]
public sealed partial class ArcaneWallRicochetComponent : Component
{
    /// <summary>
    /// Remaining wall ricochets before normal projectile impacts resume.
    /// </summary>
    [DataField(required: true)]
    public int RemainingBounces;

    // Each wall can have more than one hard fixture. Count one ricochet until all
    // of its contacts have ended; a subsequent return to that wall is a new hit.
    internal readonly Dictionary<EntityUid, int> ActiveContacts = new();
}
