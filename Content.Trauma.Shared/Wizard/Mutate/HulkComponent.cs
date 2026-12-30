// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Trauma.Shared.Wizard.Mutate;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[AutoGenerateComponentPause]
public sealed partial class HulkComponent : Component
{
    /// <summary>
    /// If it's null, hulk is permanent
    /// </summary>
    [DataField, AutoNetworkedField] // Arcane-Edit: DataField > DataField, AutoNetworkedField
    public float? Duration;

    [DataField, AutoNetworkedField]
    public float OldScale;

    [DataField, AutoNetworkedField]
    public bool LaserEyes = true;

    [DataField]
    public SoundSpecifier? SoundGunshot = new SoundPathSpecifier("/Audio/Weapons/Guns/Gunshots/laser_cannon.ogg");

    [DataField]
    public EntProtoId ShotProto = "RedHeavyLaser";

    [DataField]
    public Color? OldSkinColor;

    [DataField]
    public Color? OldEyeColor;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer))]
    [AutoPausedField]
    public TimeSpan NextRoar = TimeSpan.Zero;

    [DataField]
    public List<Color> NonHumanoidOldLayerData = new();

    /// <summary>
    /// Multiplier is actually this value + 1
    /// </summary>
    [DataField]
    public float FistDamageMultiplier = 7f;

    [DataField]
    public float MaxBonusFistDamage = 50f;

    [DataField, AutoNetworkedField] // Arcane-Edit: DataField > DataField, AutoNetworkedField
    public DamageSpecifier? StructuralDamage;

    [DataField]
    public Color SkinColor = Color.FromHex("#4EDB53");

    [DataField]
    public Color EyeColor = Color.FromHex("#910C17");

    [DataField]
    public string BaseLayerExternal = "MobHumanoidMarkingMatchSkin";

    [DataField]
    public TimeSpan RoarDelay = TimeSpan.FromSeconds(0.5);

    [DataField]
    public List<LocId> Roars = new()
    {
        "hulk-roar-1",
        "hulk-roar-2",
        "hulk-roar-3",
        "hulk-roar-4",
        "hulk-roar-5",
    };

    [DataField]
    public bool MartialsBlocked = true;

    // Arcane-Start
    /// <summary>
    /// Flat blunt bonus to fists; zero retains the normal Hulk multiplier and cap.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float FlatFistDamage;

    /// <summary>
    /// Multiplier for the frequency of the Hulk's unarmed attacks. A value of 1 keeps the normal attack rate.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float FistAttackRateMultiplier = 1f;

    /// <summary>
    /// Multiplier for freeing oneself from restraints. Zero retains instantaneous breakout.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BreakoutDurationMultiplier;

    /// <summary>
    /// Whether a physical shove is stopped without suppressing the other effects of a disarm.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PhysicalShoveImmune;

    /// <summary>
    /// Whether this Hulk resists slipping.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool SlipImmune = true;

    /// <summary>
    /// Whether this Hulk resists knockdowns, including collision knockdowns. Stun immunity is separate.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool KnockdownImmune = true;
    // Arcane-End
}
