using System.Buffers.Binary;
using System.Linq;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Humanoid.Markings;

/// <summary>
/// Compact, bounded pixel overrides for cardinal frames of a single hair marking.
/// The index packs a direction and a position in a 64 by 64 frame; each entry also stores opaque RGB.
/// </summary>
public static class MarkingPixelPaint
{
    public const int FrameSize = 64;
    public const int MaxPixels = 2048;
    public const int MaxProfilePixels = 2 * MaxPixels;

    private const int FrameArea = FrameSize * FrameSize;
    private const int EntrySize = 5;
    private const int MaxBytes = MaxPixels * EntrySize;
    private const int MaxEncodedLength = (MaxBytes + 2) / 3 * 4;

    public static bool Supports(HumanoidVisualLayers layer)
    {
        return layer is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair;
    }

    public static bool Supports(MarkingPrototype prototype)
    {
        return Supports(prototype.BodyPart) && prototype.Sprites is [SpriteSpecifier.Rsi]
            && !prototype.ForcedColoring && (prototype.Shaders?.Count ?? 0) == 0;
    }

    public static bool TryGetIndex(RsiDirection direction, int x, int y, out ushort index)
    {
        index = 0;
        if ((uint) direction >= 4 || (uint) x >= FrameSize || (uint) y >= FrameSize)
            return false;

        index = (ushort) ((int) direction * FrameArea + y * FrameSize + x);
        return true;
    }

    public static (RsiDirection Direction, int X, int Y) GetPosition(ushort index)
    {
        return ((RsiDirection) (index / FrameArea), index % FrameSize, index % FrameArea / FrameSize);
    }

    public static bool TryDecode(string? encoded, out Dictionary<ushort, Color> pixels)
    {
        pixels = new();
        if (encoded is null)
            return true;

        if (!TryRead(encoded, out var bytes))
            return false;

        for (var offset = 0; offset < bytes.Length; offset += EntrySize)
        {
            var index = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset));
            pixels.Add(index, new Color(bytes[offset + 2], bytes[offset + 3], bytes[offset + 4]));
        }

        return true;
    }

    public static string? Encode(IReadOnlyDictionary<ushort, Color> pixels)
    {
        if (pixels.Count is 0 or > MaxPixels)
            return null;

        var bytes = new byte[pixels.Count * EntrySize];
        var offset = 0;
        foreach (var (index, color) in pixels.OrderBy(pixel => pixel.Key))
        {
            if (index >= 4 * FrameArea)
                return null;

            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset), index);
            bytes[offset + 2] = color.RByte;
            bytes[offset + 3] = color.GByte;
            bytes[offset + 4] = color.BByte;
            offset += EntrySize;
        }

        return Convert.ToBase64String(bytes);
    }

    internal static void Sanitize(Dictionary<HumanoidVisualLayers, List<Marking>> markings,
        ProtoId<MarkingsGroupPrototype> group, IPrototypeManager prototypes, ref int remaining)
    {
        prototypes.TryIndex(group, out var groupPrototype);
        foreach (var (layer, list) in markings)
        {
            var canPaint = groupPrototype != null && Supports(layer)
                && !(groupPrototype.Appearances.GetValueOrDefault(layer)?.MatchSkin ?? false);
            for (var i = 0; i < list.Count; i++)
            {
                var marking = list[i];
                if (marking.PixelPaint is not { } paint)
                    continue;

                if (!canPaint || remaining == 0 || !prototypes.TryIndex(marking.MarkingId, out var prototype)
                    || prototype.BodyPart != layer || !Supports(prototype) || !TryRead(paint, out var bytes)
                    || bytes.Length / EntrySize > remaining)
                {
                    list[i] = marking with { PixelPaint = null };
                    continue;
                }

                remaining -= bytes.Length / EntrySize;
            }
        }
    }

    private static bool TryRead(string encoded, out byte[] bytes)
    {
        bytes = [];
        if (encoded.Length is 0 or > MaxEncodedLength || encoded.Length % 4 != 0)
            return false;

        var count = encoded.Length / 4 * 3;
        if (encoded[^1] == '=')
            count--;
        if (encoded[^2] == '=')
            count--;

        if (count is <= 0 or > MaxBytes || count % EntrySize != 0)
            return false;

        var data = new byte[count];
        if (!Convert.TryFromBase64String(encoded, data, out var written) || written != count)
            return false;

        var previous = -1;
        for (var offset = 0; offset < data.Length; offset += EntrySize)
        {
            var index = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
            if (index <= previous || index >= 4 * FrameArea)
                return false;

            previous = index;
        }

        bytes = data;
        return true;
    }
}
