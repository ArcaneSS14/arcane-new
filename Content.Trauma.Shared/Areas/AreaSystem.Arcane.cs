using Content.Arcane.Common.Blob;
using Robust.Shared.Map;

namespace Content.Trauma.Shared.Areas;

public sealed partial class AreaSystem
{
    [SubscribeLocalEvent]
    private void OnBlobStationAreaQuery(ref BlobStationAreaQueryEvent args)
        => args.IsStationArea = IsBlobStationArea;

    private bool IsBlobStationArea(EntityUid grid, EntityCoordinates coordinates)
        => GetArea(grid, coordinates) is { } area && HasComp<StationAreaComponent>(area);
}
