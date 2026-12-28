using Robust.Shared.Audio;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Arcane.Shared.Weapons.Ranged;

/// <summary>A battery gun whose projectile can sustain one contact while the gun remains held.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class LinkedStaminaGunComponent : Component
{
    [DataField] public float Range = 6f;
    [DataField] public TimeSpan Interval = TimeSpan.FromSeconds(0.5);
    [DataField] public float ChargeFractionPerTick = 0.025f;
    [DataField] public float StaminaPerTick = 18f;
    [DataField] public float Slowdown = 0.3f;
    [DataField] public TimeSpan FallDelay = TimeSpan.FromSeconds(2);
    [DataField] public TimeSpan FallDuration = TimeSpan.FromSeconds(4);
    [DataField] public EntProtoId SlowStatus = "LinkedElectrodeSlowdown";
    [DataField] public EntProtoId HoldStatus = "LinkedElectrodeHold";
    [DataField(required: true)] public SpriteSpecifier Wire = default!;
    [DataField] public SpriteSpecifier? EnergizedWire;
    [DataField] public SoundSpecifier? ShockSound;
    [DataField] public TimeSpan RetractDuration = TimeSpan.FromSeconds(0.3);
    [DataField] public SpriteSpecifier? RetractTip;
    [DataField] public Color RetractTipColor = Color.White;
    [DataField] public EntProtoId? MissEffect;

    // Replicated only so a client does not predict another shot while the lead is out.
    [DataField, AutoNetworkedField] public EntityUid? Electrode;
}

/// <summary>Server-owned lifetime of exactly one projectile, from firing to disconnect.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class LinkedElectrodeComponent : Component
{
    [DataField] public EntityUid? Gun;
    [DataField] public EntityUid? User;
    [DataField] public EntityUid? Target;
    public EntityUid? ShockAudio;
    [DataField] public EntProtoId? AppliedSlow;
    [DataField] public EntProtoId? AppliedHold;
    [DataField] public bool DroppedTarget;
    [DataField] public TimeSpan? FirstFallDelay;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField] public TimeSpan ConnectedAt;
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField] public TimeSpan NextTick;
}
