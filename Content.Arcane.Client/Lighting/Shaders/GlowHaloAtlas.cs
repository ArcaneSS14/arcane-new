using System;
using System.Collections.Generic;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Graphics;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Client.Lighting.Shaders;

/// <summary>
/// Caches pre-blurred smooth halos for immutable RSI frames in a single linear-filtered atlas so
/// steady-state halo rendering only needs two texture taps per pixel.
/// </summary>
internal sealed class GlowHaloAtlas : IDisposable
{
    private static readonly ProtoId<ShaderPrototype> UnshadedBakeShader = "UnshadedGlowHaloBake";
    private static readonly ProtoId<ShaderPrototype> LightBakeShader = "LightGlowHaloBake";

    private const int AtlasSize = 1024;
    private const int CellPadding = 1;
    private const int MaxFrameDimension = 128;

    private readonly IClyde _clyde;
    private readonly ShaderInstance _unshadedBakeTemplate;
    private readonly ShaderInstance _lightBakeTemplate;
    private readonly Dictionary<BakeShaderKey, ShaderInstance> _bakeShaders = new();
    private readonly Dictionary<CacheKey, Vector4> _entries = new();
    private readonly List<PendingBake> _pendingBakes = new();

    private IRenderTexture? _target;
    private int _cursorX = CellPadding;
    private int _cursorY = CellPadding;
    private int _shelfHeight;
    private bool _needsReset;
    private bool _needsClear = true;

    public GlowHaloAtlas(IClyde clyde, IPrototypeManager prototypes)
    {
        _clyde = clyde;
        _unshadedBakeTemplate = prototypes.Index(UnshadedBakeShader).Instance().Duplicate();
        _lightBakeTemplate = prototypes.Index(LightBakeShader).Instance().Duplicate();
    }

    public Texture? AtlasTexture => _target?.Texture;

    public int Generation { get; private set; }

    public void BeginFrame()
    {
        if (!_needsReset)
            return;

        _entries.Clear();
        _pendingBakes.Clear();
        _cursorX = CellPadding;
        _cursorY = CellPadding;
        _shelfHeight = 0;
        _needsReset = false;
        _needsClear = true;
    }

    public bool TryGetOrQueue(Texture texture, bool lamp, int margin, out Vector4 haloUv)
    {
        // Only cache immutable RSI atlas frames; dynamic or oversized textures fall back to the direct smooth shader.
        if (texture is not AtlasTexture atlas
            || atlas.Width <= 0
            || atlas.Height <= 0
            || atlas.Width > MaxFrameDimension
            || atlas.Height > MaxFrameDimension)
        {
            haloUv = default;
            return false;
        }

        var key = new CacheKey(atlas, lamp);
        if (_entries.TryGetValue(key, out haloUv))
            return true;

        var cellWidth = atlas.Width + margin * 2;
        var cellHeight = atlas.Height + margin * 2;
        if (!TryAllocateCell(cellWidth, cellHeight, out var cellX, out var cellY))
        {
            // Defer clearing until the start of the next frame so cells already handed out this frame stay valid.
            _needsReset = true;
            haloUv = default;
            return false;
        }

        EnsureTarget();

        const float inv = 1f / AtlasSize;
        haloUv = new Vector4(
            cellX * inv,
            (AtlasSize - (cellY + cellHeight)) * inv,
            (cellX + cellWidth) * inv,
            (AtlasSize - cellY) * inv);

        _entries.Add(key, haloUv);
        _pendingBakes.Add(new PendingBake(atlas, lamp, cellX, cellY, cellWidth, cellHeight, margin));
        return true;
    }

    public void FlushBakes(IRenderHandle renderHandle)
    {
        if (_target == null || (_pendingBakes.Count == 0 && !_needsClear))
            return;

        var clearColor = _needsClear ? Color.Transparent : (Color?) null;
        _needsClear = false;

        var handle = renderHandle.DrawingHandleScreen;
        var previousModulate = handle.Modulate;

        renderHandle.RenderInRenderTarget(_target, () =>
        {
            renderHandle.SetScissor(null);
            handle.SetTransform(Matrix3x2.Identity);
            handle.Modulate = Color.White;
            ShaderInstance? activeShader = null;

            try
            {
                for (var i = 0; i < _pendingBakes.Count; i++)
                {
                    var bake = _pendingBakes[i];
                    var shader = GetBakeShader(bake.Lamp, bake.Texture.Size);
                    if (!ReferenceEquals(activeShader, shader))
                    {
                        handle.UseShader(shader);
                        activeShader = shader;
                    }

                    var dest = new UIBox2(bake.X, bake.Y, bake.X + bake.Width, bake.Y + bake.Height);
                    var region = new UIBox2(-bake.Margin, -bake.Margin, bake.Texture.Width + bake.Margin, bake.Texture.Height + bake.Margin);
                    handle.DrawTextureRectRegion(bake.Texture, dest, region, Color.White);
                }
            }
            finally
            {
                handle.UseShader(null);
                handle.Modulate = previousModulate;
            }
        }, clearColor);

        _pendingBakes.Clear();
    }

    public void ReleaseTarget()
    {
        _entries.Clear();
        _pendingBakes.Clear();
        _cursorX = CellPadding;
        _cursorY = CellPadding;
        _shelfHeight = 0;
        _needsReset = false;
        _needsClear = true;

        if (_target == null)
            return;

        _target.Dispose();
        _target = null;
        Generation++;
    }

    public void Dispose()
    {
        ReleaseTarget();
        _unshadedBakeTemplate.Dispose();
        _lightBakeTemplate.Dispose();

        foreach (var shader in _bakeShaders.Values)
            shader.Dispose();

        _bakeShaders.Clear();
    }

    private void EnsureTarget()
    {
        if (_target != null)
            return;

        _target = _clyde.CreateRenderTarget(
            new Vector2i(AtlasSize, AtlasSize),
            new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb),
            new TextureSampleParameters { Filter = true },
            name: "arcane-glow-halo-atlas");
        _needsClear = true;
        Generation++;
    }

    private bool TryAllocateCell(int cellWidth, int cellHeight, out int x, out int y)
    {
        if (_cursorX + cellWidth + CellPadding > AtlasSize)
        {
            _cursorX = CellPadding;
            _cursorY += _shelfHeight + CellPadding;
            _shelfHeight = 0;
        }

        if (_cursorY + cellHeight + CellPadding > AtlasSize)
        {
            x = 0;
            y = 0;
            return false;
        }

        x = _cursorX;
        y = _cursorY;
        _cursorX += cellWidth + CellPadding;
        if (cellHeight > _shelfHeight)
            _shelfHeight = cellHeight;

        return true;
    }

    private ShaderInstance GetBakeShader(bool lamp, Vector2i frameSize)
    {
        // Clyde reads ShaderInstance parameters lazily during queue flush, so each (lamp, frameSize) keeps its own instance.
        var key = new BakeShaderKey(lamp, frameSize);
        if (_bakeShaders.TryGetValue(key, out var shader))
            return shader;

        shader = (lamp ? _lightBakeTemplate : _unshadedBakeTemplate).Duplicate();
        shader.SetParameter("frame_size", (Vector2) frameSize);
        _bakeShaders.Add(key, shader);
        return shader;
    }

    private readonly record struct CacheKey(AtlasTexture Texture, bool Lamp);

    private readonly record struct BakeShaderKey(bool Lamp, Vector2i FrameSize);

    private readonly record struct PendingBake(
        AtlasTexture Texture,
        bool Lamp,
        int X,
        int Y,
        int Width,
        int Height,
        int Margin);
}
