namespace Content.Arcane.Shared.Weapons.Ranged;

/// <summary>
/// Limits weapons on a direct actor or on a relayed active mutation entity.
/// Each named rule is evaluated independently; removing one source cannot remove another's restriction.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class GunUseRestrictionComponent : Component
{
    [DataField, AutoNetworkedField]
    public Dictionary<string, GunUseRestrictionRule> Rules = new();
}
