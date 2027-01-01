using Content.Shared.Inventory;

namespace Content.Arcane.Shared.Weapons.Ranged;

/// <summary>
/// Limits the weapons the wearer of this equipped item may fire.
/// Each rule uses the same filter semantics as a direct actor restriction.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class EquippedGunUseRestrictionComponent : Component
{
    /// <summary>
    /// Rules keyed by source ID. While the item occupies a matching slot, every applicable rule must allow the shot.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<string, GunUseRestrictionRule> Rules = new();

    /// <summary>
    /// Which equipped slots activate this restriction. Carrying the item in storage does not count.
    /// </summary>
    [DataField, AutoNetworkedField]
    public SlotFlags Slots = SlotFlags.WITHOUT_POCKET & ~SlotFlags.SUITSTORAGE;
}
