using Content.Shared.Tools;
using Robust.Shared.Prototypes;

namespace Content.Shared.Tools.Systems;

[ByRefEvent]
public record struct EngineeringToolDelayEvent(EntityUid Tool, IEnumerable<ProtoId<ToolQualityPrototype>> Qualities, float Multiplier = 1f);
