using System.IO;
using System.Text.Json;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

namespace Content.Client._Arcane.Humanoid.HairPaint;

/// <summary>
/// Read-only first frames from a native marking. Alpha, not the visibly tinted color,
/// defines which source pixels can be painted.
/// </summary>
internal sealed class HairPaintSource(Vector2i size, Rgba32[][] frames)
{
    public Vector2i Size { get; } = size;

    public Rgba32 Pixel(RsiDirection direction, int x, int y) => frames[(int) direction][y * Size.X + x];

    public static bool IsSupported(MarkingPrototype prototype, SpriteSystem sprites)
    {
        if (prototype.Sprites.Count != 1 || prototype.Sprites[0] is not SpriteSpecifier.Rsi rsi)
            return false;

        if (prototype.ForcedColoring || prototype.Shaders?.ContainsKey(rsi.RsiState) == true)
            return false;

        var state = sprites.GetState(rsi);
        return state.RsiDirections == RsiDirectionType.Dir4 && !state.IsAnimated
            && state.Size.X is > 0 and <= MarkingPixelPaint.FrameSize
            && state.Size.Y is > 0 and <= MarkingPixelPaint.FrameSize;
    }

    public static HairPaintSource? TryLoad(MarkingPrototype prototype, SpriteSystem sprites, IResourceCache resources)
    {
        if (!IsSupported(prototype, sprites) || prototype.Sprites[0] is not SpriteSpecifier.Rsi rsi)
            return null;

        var size = sprites.GetState(rsi).Size;
        var path = new ResPath("/Textures") / rsi.RsiPath;
        var frameStart = 0;
        Image<Rgba32>? image = null;
        try
        {
            if (resources.TryContentFileRead(path / (rsi.RsiState + ".png"), out var opened))
            {
                using (opened)
                    image = Image.Load<Rgba32>(opened);
            }
            else if (resources.TryContentFileRead(path.WithExtension("rsic"), out var packed))
            {
                // In a packaged client the source frames are still available in the optimized RSI atlas.
                using (packed)
                    image = Image.Load<Rgba32>(packed);

                var metadata = image.Metadata.GetPngMetadata().TextData;
                frameStart = -1;
                foreach (var entry in metadata)
                {
                    if (entry.Keyword != "robusttoolbox_rsic_meta")
                        continue;

                    using var document = JsonDocument.Parse(entry.Value);
                    frameStart = PackedFrameStart(document.RootElement, rsi.RsiState);
                    break;
                }
            }

            return image is not null && frameStart >= 0 ? Extract(size, image, frameStart) : null;
        }
        catch (Exception exception) when (exception is IOException or ImageFormatException or JsonException)
        {
            return null;
        }
        finally
        {
            image?.Dispose();
        }
    }

    private static int PackedFrameStart(JsonElement manifest, string stateName)
    {
        if (!manifest.TryGetProperty("states", out var states) || states.ValueKind != JsonValueKind.Array)
            return -1;

        var preceding = 0;
        foreach (var state in states.EnumerateArray())
        {
            if (state.TryGetProperty("name", out var name) && name.GetString() == stateName)
                return preceding;

            var count = state.TryGetProperty("directions", out var directions) ? directions.GetInt32() : 1;
            if (count < 1 || count > 8)
                return -1;

            if (!state.TryGetProperty("delays", out var delays) || delays.ValueKind != JsonValueKind.Array)
            {
                preceding += count;
                continue;
            }

            foreach (var direction in delays.EnumerateArray())
                preceding += Math.Max(1, direction.GetArrayLength());
        }

        return -1;
    }

    private static HairPaintSource? Extract(Vector2i size, Image<Rgba32> image, int start)
    {
        var cols = image.Width / size.X;
        var rows = image.Height / size.Y;
        if (cols == 0 || rows == 0 || start > cols * rows - 4)
            return null;

        var frames = new Rgba32[4][];
        var any = false;
        for (var direction = 0; direction < frames.Length; direction++)
        {
            var frame = start + direction;
            var ox = frame % cols * size.X;
            var oy = frame / cols * size.Y;
            var colors = new Rgba32[size.X * size.Y];
            for (var y = 0; y < size.Y; y++)
            for (var x = 0; x < size.X; x++)
            {
                var pixel = image[ox + x, oy + y];
                colors[y * size.X + x] = pixel;
                any |= pixel.A > 0;
            }
            frames[direction] = colors;
        }

        return any ? new HairPaintSource(size, frames) : null;
    }
}
