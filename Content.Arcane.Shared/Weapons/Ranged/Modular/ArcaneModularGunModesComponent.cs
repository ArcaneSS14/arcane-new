using System.Diagnostics.CodeAnalysis;
using Content.Shared.Damage;
using Content.Shared.Weapons.Ranged.Components;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Weapons.Ranged.Modular;

/// <summary>Opt-in weapon behavior associated with selectable ammunition modes.</summary>
[RegisterComponent]
public sealed partial class ArcaneModularGunModesComponent : Component
{
    [DataField(required: true)]
    public Dictionary<ProtoId<SelectableAmmoPrototype>, ModularGunMode> Modes = new();

    public bool TryGetMode(AmmoSelectorComponent selector, [NotNullWhen(true)] out ModularGunMode? mode)
    {
        mode = null;
        return selector.CurrentlySelected is { } selected && Modes.TryGetValue(selected, out mode);
    }
}

[DataDefinition]
public sealed partial class ModularGunMode
{
    /// <summary>Mode-specific in-hand and worn sprite prefix.</summary>
    [DataField(required: true)]
    public string Prefix = default!;

    [DataField]
    public SelectiveFire FireMode = SelectiveFire.SemiAuto;

    [DataField]
    public int? ShotsPerBurst;

    [DataField]
    public float? BurstFireRate;

    [DataField]
    public float? BurstCooldown;

    /// <summary>Additive spread changes, composed with the existing wield bonus.</summary>
    [DataField]
    public Angle MinAngleBonus;

    [DataField]
    public Angle MaxAngleBonus;

    [DataField]
    public float ProjectileSpeedMultiplier = 1f;

    /// <summary>Disables ranged attacks while allowing normal melee input.</summary>
    [DataField]
    public bool BlockShooting;

    [DataField]
    public DamageSpecifier? MeleeDamage;

    [DataField]
    public SoundSpecifier? MeleeHitSound;

    [DataField]
    public Angle? MeleeAngle;

    [DataField]
    public Angle? MeleeWideAnimationRotation;

    [DataField]
    public Angle? MeleeAnimationRotation;

    [DataField]
    public bool? MeleeFlipAnimation;

    [DataField]
    public EntProtoId? MeleeMissAnimation;

    [DataField]
    public EntProtoId? MeleeAnimation;
}
