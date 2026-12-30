namespace Content.Arcane.Shared.Weapons.Ranged;

/// <summary>
/// Limits weapons on a direct actor or on a relayed active mutation entity.
/// Each named rule is evaluated independently; removing one source cannot remove another's restriction.
/// Prototype rules are static. Runtime sources register and remove their own rule IDs through the system.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, Access(typeof(GunUseRestrictionSystem))]
public sealed partial class GunUseRestrictionComponent : Component
{
    /// <summary>
    /// Rules keyed by source ID. Every applicable rule must allow the shot; removing one leaves the others in effect.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<string, GunUseRestrictionRule> Rules = new();
}
