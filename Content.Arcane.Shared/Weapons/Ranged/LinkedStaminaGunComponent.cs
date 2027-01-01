using Content.Shared.Movement.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Arcane.Shared.Weapons.Ranged;

/// <summary>
/// A battery gun whose projectile can sustain one contact while the physical item remains exposed and in reach.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class LinkedStaminaGunComponent : Component
{
    /// <summary>
    /// Maximum allowed separation between the source and projectile, in world units.
    /// </summary>
    [DataField]
    public float Range = 6f;

    /// <summary>
    /// Time between powered contact pulses.
    /// </summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// Fraction of the battery maximum charge consumed per pulse, from zero exclusive to one inclusive.
    /// </summary>
    [DataField]
    public float ChargeFractionPerTick = 0.025f;

    /// <summary>
    /// Base stamina damage requested per powered pulse, before resistance.
    /// </summary>
    [DataField]
    public float StaminaPerTick = 18f;

    /// <summary>
    /// Base fractional movement slowdown, before stamina resistance.
    /// </summary>
    [DataField]
    public float Slowdown = 0.3f;

    /// <summary>
    /// Base sustained-contact duration before attempting delayed knockdown.
    /// </summary>
    [DataField]
    public TimeSpan FallDelay = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Base knockdown duration, before resistance modifies it.
    /// </summary>
    [DataField]
    public TimeSpan FallDuration = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Status effect prototype maintained for the linked movement slowdown.
    /// </summary>
    [DataField]
    public EntProtoId SlowStatus = MovementModStatusSystem.LinkedElectrodeSlowdown;

    /// <summary>
    /// Status effect prototype maintained when knockdown would expire between pulses.
    /// </summary>
    [DataField]
    public EntProtoId HoldStatus = "LinkedElectrodeHold";

    /// <summary>
    /// Sprite used for the wire during flight or unpowered contact.
    /// </summary>
    [DataField(required: true)]
    public SpriteSpecifier Wire = default!;

    /// <summary>
    /// Optional wire sprite shown while the link is energized.
    /// </summary>
    [DataField]
    public SpriteSpecifier? EnergizedWire;

    /// <summary>
    /// Optional audio played for the energized contact.
    /// </summary>
    [DataField]
    public SoundSpecifier? ShockSound;

    /// <summary>
    /// Optional endpoint sprite used during the retract animation.
    /// </summary>
    [DataField]
    public SpriteSpecifier? RetractTip;

    /// <summary>
    /// Tint of the optional retract endpoint sprite.
    /// </summary>
    [DataField]
    public Color RetractTipColor = Color.White;

    /// <summary>
    /// Optional visual effect at the missed contact location.
    /// </summary>
    [DataField]
    public EntProtoId? MissEffect;

    /// <summary>
    /// Active electrode entity, replicated to prevent client prediction while the link exists.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Electrode;
}

/// <summary>
/// Server-owned lifetime of exactly one projectile, from firing to disconnect.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class LinkedElectrodeComponent : Component
{
    /// <summary>
    /// Source weapon entity while this projectile belongs to a link.
    /// </summary>
    [DataField]
    public EntityUid? Gun;

    /// <summary>
    /// Original user entity for damage attribution while the source remains valid.
    /// </summary>
    [DataField]
    public EntityUid? User;

    /// <summary>
    /// Entity currently hit by the embedded projectile, if present.
    /// </summary>
    [DataField]
    public EntityUid? Target;
    public EntityUid? ShockAudio;
    public float FlightSpeed;

    /// <summary>
    /// Slowdown status currently maintained by this contact.
    /// </summary>
    [DataField]
    public EntProtoId? AppliedSlow;

    /// <summary>
    /// Additional hold status currently maintained by this contact.
    /// </summary>
    [DataField]
    public EntProtoId? AppliedHold;

    /// <summary>
    /// Whether the first knockdown occurred; subsequent refreshes do not drop held items again.
    /// </summary>
    [DataField]
    public bool DroppedTarget;

    /// <summary>
    /// Effective first knockdown delay sampled after resistance checks.
    /// </summary>
    [DataField]
    public TimeSpan? FirstFallDelay;

    /// <summary>
    /// Game timestamp when this contact first became embedded.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ConnectedAt;

    /// <summary>
    /// Game timestamp of the next powered pulse.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;
}
