using System.Linq;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;

namespace Content.Shared.Body;

public abstract partial class SharedVisualBodySystem
{
    private Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> SanitizePaintRequest(
        EntityUid entity,
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> request)
    {
        if (!TryGatherMarkingsData(entity, null, out _, out var data, out var existing))
            return new();

        var remaining = MarkingPixelPaint.MaxProfilePixels;
        foreach (var (organ, layers) in existing)
        {
            if (!data.TryGetValue(organ, out var organData))
                continue;

            var untouched = layers
                .Where(pair => !request.TryGetValue(organ, out var changes) || !changes.ContainsKey(pair.Key))
                .ToDictionary(pair => pair.Key, pair => new List<Marking>(pair.Value));
            MarkingPixelPaint.Sanitize(untouched, organData.Group, ProtoMan, ref remaining);
        }

        var result = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (organ, layers) in request)
        {
            if (!data.TryGetValue(organ, out var organData))
                continue;

            var copy = layers.Where(pair => organData.Layers.Contains(pair.Key))
                .ToDictionary(pair => pair.Key, pair => new List<Marking>(pair.Value));
            MarkingPixelPaint.Sanitize(copy, organData.Group, ProtoMan, ref remaining);
            result[organ] = copy;
        }

        return result;
    }
}
