using System.Numerics;
using Content.Client.UserInterface.Motion;
using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Client._Arcane.Audio.Jukebox;

/// <summary>
/// Draws a decorative, locally generated jukebox spectrum. It does not sample audio or send network updates.
/// </summary>
public sealed class JukeboxVisualizer : Control
{
    private const int Columns = 32;
    private const int Rows = 16;
    private const int RowsPerBand = 4;
    private const int BandCapacity = Columns * RowsPerBand * 6;
    private const float SampleInterval = 1f / 30f;

    private static readonly Color Screen = Color.FromHex("#091521");
    private static readonly Color Surround = Color.FromHex("#101F30");
    private static readonly Color Grid = Color.FromHex("#203748");
    private static readonly Color IdleFloor = Color.FromHex("#244E60");
    private static readonly Color ActiveFloor = Color.FromHex("#376F81");
    private static readonly Color Peak = Color.FromHex("#B6E9FF");

    private static readonly Color[] Spectrum =
    [
        Color.FromHex("#379FAD"),
        Color.FromHex("#54BBD9"),
        Color.FromHex("#758FE1"),
        Color.FromHex("#C192E5")
    ];

    private readonly IConfigurationManager _configuration = IoCManager.Resolve<IConfigurationManager>();
    private readonly float[] _levels = new float[Columns];
    private readonly float[] _peaks = new float[Columns];
    private readonly Vector2[] _segments = new Vector2[BandCapacity * Spectrum.Length];
    private readonly Vector2[] _peakVertices = new Vector2[Columns * 6];
    private readonly Vector2[] _floorVertices = new Vector2[Columns * 6];
    private readonly Vector2[] _gridVertices = new Vector2[(Rows + Columns / 4) * 2];
    private readonly int[] _bandCounts = new int[Spectrum.Length];

    private bool _playing;
    private bool _animate;
    private bool _meshDirty = true;
    private int _trackSeed;
    private float _seedPhase;
    private float _clock;
    private float _pendingTime;
    private Vector2i _meshSize;

    public bool Playing
    {
        get => _playing;
        set
        {
            if (_playing == value)
                return;

            _playing = value;
            _meshDirty = true;
        }
    }

    /// <summary>
    /// An optional stable seed identifying the selected track. It varies the visual rhythm.
    /// </summary>
    public int TrackSeed
    {
        get => _trackSeed;
        set
        {
            if (_trackSeed == value)
                return;

            _trackSeed = value;
            _seedPhase = (value & 1023) * (MathF.Tau / 1024f);
            _pendingTime = 0f;
            _clock = 0f;
            for (var i = 0; i < Columns; i++)
            {
                _levels[i] = 0f;
                _peaks[i] = 0f;
            }

            _meshDirty = true;
        }
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        // Hidden controls are skipped by the UI tree. A stopped player requires no sampling.
        var animate = _playing
            && _configuration.GetCVar(UiMotionSettings.Enabled)
            && !_configuration.GetCVar(UiMotionSettings.Reduce)
            && !_configuration.GetCVar(CCVars.ReducedMotion);
        if (_animate != animate)
        {
            _animate = animate;
            _meshDirty = true;
        }

        if (!animate)
            return;

        _pendingTime += args.DeltaSeconds;
        if (_pendingTime < SampleInterval)
            return;

        // Advance once, even after a stalled frame; do not loop to catch up.
        var elapsed = MathF.Min(0.10f, _pendingTime);
        _pendingTime = 0f;
        _clock += elapsed;

        // Each phase below is an integral multiple of 0.25, so wrapping is seamless.
        if (_clock >= 8f * MathF.PI)
            _clock -= 8f * MathF.PI;

        for (var i = 0; i < Columns; i++)
        {
            var target = GetLevel(i, _clock);
            var factor = MathF.Min(1f, elapsed * (target > _levels[i] ? 13f : 5f));
            var level = _levels[i] + (target - _levels[i]) * factor;
            _levels[i] = level;
            _peaks[i] = MathF.Max(level, _peaks[i] - elapsed * 2.8f);
        }

        _meshDirty = true;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var size = PixelSize;
        if (size.X <= 1 || size.Y <= 1)
            return;

        handle.DrawRect(new UIBox2(0, 0, size.X, size.Y), Surround);
        var inset = MathF.Max(1f, MathF.Round(UIScale));
        if (size.X <= 2f * inset || size.Y <= 2f * inset)
            return;

        handle.DrawRect(new UIBox2(inset, inset, size.X - inset, size.Y - inset), Screen);

        if (size.X < 110f * UIScale || size.Y < 58f * UIScale)
            return;

        if (_meshSize != size)
        {
            _meshSize = size;
            RebuildStaticGeometry(size);
            _meshDirty = true;
        }

        if (_meshDirty)
        {
            RebuildSpectrumGeometry(size);
            _meshDirty = false;
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.LineList, _gridVertices.AsSpan(), Grid);
        if (!_playing)
        {
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _floorVertices.AsSpan(), IdleFloor);
            return;
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _floorVertices.AsSpan(), ActiveFloor);
        for (var i = 0; i < Spectrum.Length; i++)
        {
            if (_bandCounts[i] != 0)
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _segments.AsSpan(i * BandCapacity, _bandCounts[i]), Spectrum[i]);
        }

        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleList, _peakVertices.AsSpan(), Peak);
    }

    private float GetLevel(int column, float time)
    {
        var x = (column + 0.5f) / Columns;
        var wave = 0.5f + 0.5f * MathF.Sin(time * 4.5f + x * 15f + _seedPhase);
        var detail = 0.5f + 0.5f * MathF.Sin(time * 6.25f - x * 41f + _seedPhase * 2f);
        var crest = 0.5f + 0.5f * MathF.Sin(x * MathF.Tau * 2f - time * 1.25f + _seedPhase);
        var pulse = 0.5f + 0.5f * MathF.Sin(time * 2.75f + _seedPhase);
        var tilt = 1f - 0.39f * x;
        return Math.Clamp(2.2f + tilt * (wave * 6.2f + detail * 3.8f + crest * 3.7f + pulse * 1.6f), 1f, Rows);
    }

    private void RebuildStaticGeometry(Vector2i size)
    {
        var inset = GetPlotInset(size);
        var inner = (Vector2) size - inset * 2f;
        var step = new Vector2(inner.X / Columns, inner.Y / (Rows + 1));
        var cursor = 0;

        for (var row = 1; row <= Rows; row++)
        {
            var y = size.Y - inset.Y - row * step.Y;
            _gridVertices[cursor++] = new Vector2(inset.X, y);
            _gridVertices[cursor++] = new Vector2(size.X - inset.X, y);
        }

        for (var column = 0; column < Columns; column += 4)
        {
            var x = inset.X + column * step.X;
            _gridVertices[cursor++] = new Vector2(x, inset.Y);
            _gridVertices[cursor++] = new Vector2(x, size.Y - inset.Y);
        }

        var gap = MathF.Max(1f, MathF.Round(step.X * 0.22f));
        var bottom = size.Y - inset.Y;
        var floorHeight = MathF.Max(1f, MathF.Round(step.Y * 0.28f));

        for (var column = 0; column < Columns; column++)
        {
            var left = MathF.Round(inset.X + column * step.X + gap * 0.5f);
            var right = MathF.Round(inset.X + (column + 1) * step.X - gap * 0.5f);
            WriteQuad(_floorVertices, column * 6, left, bottom - floorHeight, MathF.Max(left + 1f, right), bottom);
        }
    }

    private void RebuildSpectrumGeometry(Vector2i size)
    {
        for (var i = 0; i < _bandCounts.Length; i++)
            _bandCounts[i] = 0;

        if (!_playing)
            return;

        var inset = GetPlotInset(size);
        var inner = (Vector2) size - inset * 2f;
        var step = new Vector2(inner.X / Columns, inner.Y / (Rows + 1));
        var gap = MathF.Max(1f, MathF.Round(step.X * 0.22f));
        var segmentHeight = MathF.Max(1f, MathF.Floor(step.Y * 0.66f));
        var bottom = size.Y - inset.Y;

        for (var column = 0; column < Columns; column++)
        {
            var staticLevel = _animate ? 0f : GetLevel(column, 0f);
            var lit = Math.Clamp((int) MathF.Round(_animate ? _levels[column] : staticLevel), 1, Rows);
            var left = MathF.Round(inset.X + column * step.X + gap * 0.5f);
            var right = MathF.Max(left + 1f, MathF.Round(inset.X + (column + 1) * step.X - gap * 0.5f));

            for (var row = 0; row < lit; row++)
            {
                var band = row / RowsPerBand;
                var y = MathF.Round(bottom - (row + 1) * step.Y);
                WriteQuad(_segments, band * BandCapacity + _bandCounts[band], left, y - segmentHeight, right, y);
                _bandCounts[band] += 6;
            }

            var peak = Math.Clamp((int) MathF.Ceiling(_animate ? _peaks[column] : staticLevel), lit, Rows);
            var capHeight = MathF.Max(1f, MathF.Round(UIScale));
            var peakTop = MathF.Max(inset.Y, MathF.Round(bottom - (peak + 1) * step.Y) - segmentHeight - 2f * capHeight);
            WriteQuad(_peakVertices, column * 6, left, peakTop, right, peakTop + capHeight);
        }
    }

    private static Vector2 GetPlotInset(Vector2i size)
    {
        return new Vector2(MathF.Round(size.X * 0.045f), MathF.Round(size.Y * 0.09f));
    }

    private static void WriteQuad(Vector2[] vertices, int index, float left, float top, float right, float bottom)
    {
        vertices[index] = new Vector2(left, top);
        vertices[index + 1] = new Vector2(right, top);
        vertices[index + 2] = new Vector2(right, bottom);
        vertices[index + 3] = new Vector2(left, top);
        vertices[index + 4] = new Vector2(right, bottom);
        vertices[index + 5] = new Vector2(left, bottom);
    }
}
