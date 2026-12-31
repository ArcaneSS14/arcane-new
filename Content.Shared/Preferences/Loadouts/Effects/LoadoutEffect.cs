using System.Diagnostics.CodeAnalysis;
using Robust.Shared.Player;
using Robust.Shared.Utility;
using Robust.Shared.Prototypes; // Arcane

namespace Content.Shared.Preferences.Loadouts.Effects;

[ImplicitDataDefinitionForInheritors]
public abstract partial class LoadoutEffect
{
    /// <summary>
    /// Tries to validate the effect.
    /// </summary>
    public abstract bool Validate(
        HumanoidCharacterProfile profile,
        RoleLoadout loadout,
        LoadoutPrototype proto, // Arcane
        ICommonSession? session,
        IDependencyCollection collection,
        [NotNullWhen(false)] out FormattedMessage? reason);

    // Arcane-Start
    /// <summary>
    /// Whether this effect allows the loadout to be shown independently of selection locks.
    /// </summary>
    public virtual bool IsVisible(HumanoidCharacterProfile profile, IPrototypeManager prototypes) => true;

    /// <summary>
    /// Whether this effect can permit selection without changing the profile or session requirements.
    /// Selection-dependent effects can override this to evaluate the available choices rather than current costs.
    /// </summary>
    public virtual bool CanBecomeSelectable(HumanoidCharacterProfile profile, RoleLoadout loadout, LoadoutPrototype proto, ICommonSession? session, IDependencyCollection collection)
        => Validate(profile, loadout, proto, session, collection, out _);
    // Arcane-End

    public virtual void Apply(RoleLoadout loadout) {}
}
