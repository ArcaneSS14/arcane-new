using Content.Shared.AlertLevel;
using Content.Shared.Whitelist;

namespace Content.Arcane.Shared.Weapons.Ranged;

/// <summary>
/// Gun and station-alert filters for one restriction; an applicable rule must allow the gun for the shot to proceed.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class GunUseRestrictionRule
{
    /// <summary>
    /// A null whitelist allows any gun. A non-matching whitelist denies the gun.
    /// </summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// A matching blacklist always denies the gun, even when it also matches the whitelist.
    /// </summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    /// <summary>
    /// Alerts at which this rule can be bypassed. With neither alert filter, the rule always applies.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<AlertLevelPrototype>>? BypassAlertWhitelist;

    /// <summary>
    /// Alerts at which this rule cannot be bypassed, taking precedence over the bypass whitelist.
    /// With only a bypass blacklist, other known alert levels may bypass this rule.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<AlertLevelPrototype>>? BypassAlertBlacklist;

    /// <summary>
    /// Localization key shown to the shooter when this rule denies a non-quiet shot.
    /// </summary>
    [DataField]
    public LocId Message = "gun-disabled";
}
