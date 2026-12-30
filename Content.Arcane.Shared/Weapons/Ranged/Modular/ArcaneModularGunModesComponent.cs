using System.Diagnostics.CodeAnalysis;
using Content.Shared.Damage;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Weapons.Ranged.Modular;

/// <summary>
/// Opt-in weapon behavior associated with selectable ammunition modes.
/// </summary>
[RegisterComponent]
public sealed partial class ArcaneModularGunModesComponent : Component
{
    /// <summary>
    /// Mode-specific settings keyed by supported ammunition selector prototypes.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<ProtoId<SelectableAmmoPrototype>, ModularGunMode> Modes = new();

    /// <summary>
    /// When specified, only this mode permits the native wielded cursor scope.
    /// </summary>
    [DataField]
    public ProtoId<SelectableAmmoPrototype>? RequiredScopeMode;

    internal ModularMeleeBaseline? MeleeBaseline;

    public bool TryGetMode(AmmoSelectorComponent selector, [NotNullWhen(true)] out ModularGunMode? mode)
    {
        mode = null;
        return selector.CurrentlySelected is { } selected && Modes.TryGetValue(selected, out mode);
    }
}

[DataDefinition]
public sealed partial class ModularGunMode
{
    /// <summary>
    /// Mode-specific in-hand and worn sprite prefix.
    /// </summary>
    [DataField(required: true)]
    public string Prefix = default!;

    /// <summary>
    /// Available and selected firing mode while this configuration is active.
    /// </summary>
    [DataField]
    public SelectiveFire FireMode = SelectiveFire.SemiAuto;

    /// <summary>
    /// Optional replacement for the weapon burst size.
    /// </summary>
    [DataField]
    public int? ShotsPerBurst;

    /// <summary>
    /// Optional burst cadence in shots per second.
    /// </summary>
    [DataField]
    public float? BurstFireRate;

    /// <summary>
    /// Optional cooldown in seconds between bursts.
    /// </summary>
    [DataField]
    public float? BurstCooldown;

    /// <summary>
    /// Additive spread changes, composed with the existing wield bonus.
    /// </summary>
    [DataField]
    public Angle MinAngleBonus;

    /// <summary>
    /// Additive adjustment to maximum spread, composed with the existing wield bonus.
    /// </summary>
    [DataField]
    public Angle MaxAngleBonus;

    /// <summary>
    /// Multiplier applied to the configured weapon projectile speed.
    /// </summary>
    [DataField]
    public float ProjectileSpeedMultiplier = 1f;

    /// <summary>
    /// Disables ranged attacks while allowing normal melee input.
    /// </summary>
    [DataField]
    public bool BlockShooting;

    /// <summary>
    /// Damage override for this mode, or null to use the original melee profile.
    /// </summary>
    [DataField]
    public DamageSpecifier? MeleeDamage;

    /// <summary>
    /// Hit sound override, or null to use the original melee profile.
    /// </summary>
    [DataField]
    public SoundSpecifier? MeleeHitSound;

    /// <summary>
    /// Wide attack angle override, or null to use the original melee profile.
    /// </summary>
    [DataField]
    public Angle? MeleeAngle;

    /// <summary>
    /// Wide attack animation rotation override, or null to use the original profile.
    /// </summary>
    [DataField]
    public Angle? MeleeWideAnimationRotation;

    /// <summary>
    /// Attack animation rotation override, or null to use the original profile.
    /// </summary>
    [DataField]
    public Angle? MeleeAnimationRotation;

    /// <summary>
    /// Attack animation flip setting, or null to use the original profile.
    /// </summary>
    [DataField]
    public bool? MeleeFlipAnimation;

    /// <summary>
    /// Miss animation override, or null to use the original profile.
    /// </summary>
    [DataField]
    public EntProtoId? MeleeMissAnimation;

    /// <summary>
    /// Attack animation override, or null to use the original profile.
    /// </summary>
    [DataField]
    public EntProtoId? MeleeAnimation;
}

internal sealed record ModularMeleeBaseline(
    DamageSpecifier Damage,
    SoundSpecifier? HitSound,
    Angle Angle,
    Angle WideAnimationRotation,
    EntProtoId Animation,
    Angle AnimationRotation,
    bool FlipAnimation,
    EntProtoId MissAnimation)
{
    public static ModularMeleeBaseline From(MeleeWeaponComponent melee)
        => new(new DamageSpecifier(melee.Damage), melee.HitSound, melee.Angle, melee.WideAnimationRotation,
            melee.Animation, melee.AnimationRotation, melee.FlipAnimation, melee.MissAnimation);
}
