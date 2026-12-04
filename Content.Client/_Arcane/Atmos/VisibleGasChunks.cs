using Content.Shared.Atmos;
using Content.Shared.Atmos.EntitySystems;
using Robust.Client.Graphics;

namespace Content.Client.Atmos.Overlays;

internal struct VisibleGasChunks
{
    private readonly Dictionary<Vector2i, GasOverlayChunk> _chunks;
    private readonly Box2i _bounds;
    private readonly bool _useIndex;
    private readonly Vector2i _min;
    private readonly Vector2i _max;
    private Dictionary<Vector2i, GasOverlayChunk>.ValueCollection.Enumerator _all;
    private int _x;
    private int _y;
    public GasOverlayChunk Current { get; private set; }

    public VisibleGasChunks(Dictionary<Vector2i, GasOverlayChunk> chunks, Box2i bounds, bool disjoint)
    {
        _chunks = chunks;
        _bounds = bounds;
        _min = SharedGasTileOverlaySystem.GetGasChunkIndices(new Vector2i(bounds.Left, bounds.Bottom));
        _max = SharedGasTileOverlaySystem.GetGasChunkIndices(new Vector2i(bounds.Right, bounds.Top));
        var columns = (long) _max.X - _min.X + 1;
        var rows = (long) _max.Y - _min.Y + 1;
        _useIndex = disjoint && columns > 0 && rows > 0 && columns <= chunks.Count / 2L / rows;
        _all = chunks.Values.GetEnumerator();
        _x = _min.X;
        _y = _min.Y;
        Current = default!;
    }

    public readonly VisibleGasChunks GetEnumerator() => this;

    public bool MoveNext()
    {
        if (!_useIndex)
        {
            while (_all.MoveNext())
            {
                if (!SharedGasTileOverlaySystem.ChunkIntersects(_all.Current, _bounds))
                    continue;

                Current = _all.Current;
                return true;
            }

            return false;
        }

        while (_y <= _max.Y)
        {
            var index = new Vector2i(_x, _y);
            if (_x == _max.X)
            {
                _x = _min.X;
                _y++;
            }
            else
            {
                _x++;
            }

            if (!_chunks.TryGetValue(index, out var chunk))
                continue;

            Current = chunk;
            return true;
        }

        return false;
    }

    public static bool AllFitTile(Texture[][] frames)
    {
        foreach (var group in frames)
        {
            if (group == null)
                return false;

            foreach (var frame in group)
            {
                if (frame.Width > EyeManager.PixelsPerMeter || frame.Height > EyeManager.PixelsPerMeter)
                    return false;
            }
        }

        return true;
    }
}
