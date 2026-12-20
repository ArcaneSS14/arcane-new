using Content.Shared.Random;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Arcane.Server.GameRules.SecretPlus;

/// <summary>Budget, cadence and selection policy for a Secret+ rule.</summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(SecretPlusSystem))]
public sealed partial class SecretPlusComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan TimeNextEvent;

    [DataField]
    public TimeSpan EventIntervalMin;

    [DataField]
    public TimeSpan EventIntervalMax;

    // A negative balance buys disruptive events; an event may instead grant relief.
    [DataField]
    public float ChaosScore;

    [DataField]
    public float MinStartingChaos;

    [DataField]
    public float MaxStartingChaos;

    [DataField]
    public float LivingChaosChange;

    [DataField]
    public float DeadChaosChange;

    [ViewVariables]
    public float ChaosChangeVariation = 1f;

    [DataField]
    public float ChaosChangeVariationMin = 1f;

    [DataField]
    public float ChaosChangeVariationMax = 1f;

    [DataField]
    public float ChaosChangeVariationExponent = 2f;

    [DataField]
    public float ChaosOffset = 50f;

    [DataField]
    public float ChaosExponent = 1.1f;

    [DataField]
    public float ChaosMatching = 1.8f;

    [DataField]
    public float ChaosThreshold = 20f;

    [DataField]
    public float SpeedRamping;

    [DataField]
    public float ChaosPerSecurityOfficer = 50f;

    [DataField]
    public bool NoRoundstartAntags;

    [DataField]
    public bool IgnoreTimings;

    [DataField]
    public bool IgnoreIncompatible;

    [DataField]
    public ProtoId<WeightedRandomPrototype> PrimaryAntagsWeightTable = "SecretPlusPrimary";

    [DataField]
    public float PrimaryAntagChaosBias = 2f;

    [DataField]
    public ProtoId<WeightedRandomPrototype> RoundStartAntagsWeightTable = "SecretPlus";

    [ViewVariables]
    public bool SecurityBudgetApplied;

    public readonly HashSet<NetUserId> CreditedSecurityOfficers = new();
}
