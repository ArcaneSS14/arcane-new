using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Common.Construction;

/// <summary>Allows a structure's custom board to supply its flatpack result.</summary>
[ByRefEvent]
public struct GetFlatpackPrototypeEvent
{
    public EntProtoId? Prototype;
}
