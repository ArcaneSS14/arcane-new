using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Client.Humanoid;

internal static class DemonHoofGauze
{
    private static readonly ProtoId<MarkingPrototype> LeftGauze = "GauzeLowerLegLeft";
    private static readonly ProtoId<MarkingPrototype> RightGauze = "GauzeLowerLegRight";
    private static readonly ProtoId<MarkingPrototype> LeftHoof = "DemonLFootHoofed";
    private static readonly ProtoId<MarkingPrototype> RightHoof = "DemonRFootHoofed";

    internal static HumanoidVisualLayers? GetConflictingShapeLayer(ProtoId<MarkingPrototype> marking)
    {
        if (marking == LeftGauze)
            return HumanoidVisualLayers.LFootShape;

        if (marking == RightGauze)
            return HumanoidVisualLayers.RFootShape;

        return null;
    }

    internal static bool IsHidden(ProtoId<MarkingPrototype> marking, IReadOnlyDictionary<HumanoidVisualLayers, List<Marking>> markings)
    {
        if (GetConflictingShapeLayer(marking) is not { } shapeLayer || !markings.TryGetValue(shapeLayer, out var shapes))
            return false;

        var hoof = shapeLayer == HumanoidVisualLayers.LFootShape ? LeftHoof : RightHoof;
        foreach (var shape in shapes)
        {
            if (shape.MarkingId == hoof)
                return true;
        }

        return false;
    }
}
