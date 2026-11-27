// Arcane-Start
using Robust.Shared.GameObjects;

namespace Content.Medical.Shared.Surgery;

/// <summary>Allows an extension to adjust a surgery step's duration and failure risk.</summary>
[ByRefEvent]
public record struct SurgeryStepTimingEvent(
    EntityUid User,
    EntityUid Body,
    EntityUid Part,
    float IdealDuration,
    float Duration,
    float FailureChance = 0f,
    float Penalty = 1f);

/// <summary>Raised when a surgery step finishes, before its normal effects.</summary>
[ByRefEvent]
public record struct SurgeryStepOutcomeEvent(
    EntityUid User,
    EntityUid Body,
    EntityUid Part,
    float FailureChance,
    float Penalty,
    bool Botched = false);

/// <summary>Raised on the step when it fails because of its conditions.</summary>
[ByRefEvent]
public readonly record struct SurgeryStepBotchedEvent(EntityUid User, EntityUid Body, EntityUid Part);
// Arcane-End
