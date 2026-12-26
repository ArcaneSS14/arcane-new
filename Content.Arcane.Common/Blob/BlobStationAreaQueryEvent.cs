using Robust.Shared.Map;

namespace Content.Arcane.Common.Blob;

/// <summary>
/// Resolves the station area eligibility check from the area system without a project dependency.
/// </summary>
[ByRefEvent]
public struct BlobStationAreaQueryEvent
{
    public Func<EntityUid, EntityCoordinates, bool>? IsStationArea;
}
