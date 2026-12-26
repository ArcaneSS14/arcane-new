using Content.Medical.Common.Targeting;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Arcane.Server.Traits;

/// <summary>Server-owned reaction window while the social-anxiety trait is active.</summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SocialAnxietyRetaliationComponent : Component
{
    [DataField]
    public TimeSpan Window = TimeSpan.FromSeconds(30);

    [DataField]
    public float FirstDamageMultiplier = 2f;

    [DataField]
    public float RepeatDamageMultiplier = 3f;

    [DataField]
    public float RepeatChance = 0.2f;

    [DataField]
    public TargetBodyPart FirstTarget = TargetBodyPart.LeftArm;

    [DataField]
    public TargetBodyPart RepeatTarget = TargetBodyPart.Head;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan WindowUntil;
}
