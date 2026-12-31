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
    // Arcane-End

    public virtual void Apply(RoleLoadout loadout) {}
}
