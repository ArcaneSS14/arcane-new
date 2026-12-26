using System.Numerics;
using Robust.Shared.Map;

namespace Content.Client.Pinpointer.UI;

public sealed partial class StationMapWindow
{
    /// <summary>
    /// Displays private tactical markers in this station map window.
    /// </summary>
    public void SetTacticalMarkers(string stationName, EntityUid? mapUid, EntityUid owner, IReadOnlyList<Vector2> allies)
    {
        if (NavMapScreen.MapUid != mapUid)
        {
            StationName.Text = stationName;
            Set(stationName, mapUid, null);
        }

        NavMapScreen.TrackedCoordinates.Clear();
        if (mapUid is not { } grid)
            return;

        if (_entMan.TryGetComponent<TransformComponent>(owner, out var xform) && xform.GridUid == grid)
            NavMapScreen.TrackedCoordinates[new EntityCoordinates(owner, Vector2.Zero)] = (true, Color.Cyan);

        foreach (var position in allies)
            NavMapScreen.TrackedCoordinates[new EntityCoordinates(grid, position)] = (true, Color.LimeGreen);
    }
}
