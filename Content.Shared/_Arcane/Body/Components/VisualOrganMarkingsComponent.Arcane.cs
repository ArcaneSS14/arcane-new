using Content.Shared.Humanoid;
using Robust.Shared.Serialization;

namespace Content.Shared.Body;

public sealed partial class VisualOrganMarkingsComponent : ISerializationHooks
{
    [DataField("additionalMarkingLayers")]
    private HashSet<HumanoidVisualLayers>? _additionalMarkingLayers;

    void ISerializationHooks.AfterDeserialization()
    {
        if (_additionalMarkingLayers is { Count: > 0 })
            MarkingData.Layers = [.. MarkingData.Layers, .. _additionalMarkingLayers];
    }
}
