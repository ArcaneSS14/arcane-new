using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Prototypes;

namespace Content.Server._Arcane.GameTicking;

/// <summary>
/// Server-only role selections of the character that spawned this mind, not the current lobby profile.
/// </summary>
[RegisterComponent]
public sealed partial class SpawnLoadoutsComponent : Component
{
    /// <summary>
    /// Species and saved role selections at spawn. Null until the character has joined through a job.
    /// </summary>
    public (ProtoId<SpeciesPrototype> Species, IReadOnlyDictionary<string, RoleLoadout> Roles)? Selection;
}
