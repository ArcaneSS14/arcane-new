using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client.IconSmoothing.Smoothings;

/// <summary>
/// Selects a sprite state using the four cardinal neighbors.
/// </summary>
public sealed partial class DirectionSpriteSmoothing : ISpriteSmoothState
{
    [DataField(required:true)]
    public string Base { get; set; }

    [DataField(required:true)]
    public HashSet<string> Mask { get; set; }

    [DataField]
    public string LayerKey { get; set; } = "direction";

    [DataField]
    public int? Index { get; set; }

    [DataField]
    public bool LegacyFrameOrder { get; set; }

    [DataField]
    public ProtoId<ShaderPrototype>? Shader { get; set; }

    public void InitializeStates(Entity<SpriteComponent> entity, SpriteSystem sprite)
    {
        if (sprite.LayerMapTryGet(entity.AsNullable(), LayerKey, out _, false))
            return;

        sprite.LayerMapSet(entity.AsNullable(), LayerKey, sprite.AddRsiLayer(entity.AsNullable(), Base + 0, index: Index));
    }

    public IEnumerable<string> EnumerateLayerKeys()
    {
        yield return LayerKey;
    }

    public IEnumerable<SpriteLayer> EnumerateStates(HashSet<string>?[] layers, Entity<SpriteComponent> entity, SpriteSystem sprite)
    {
        var match = DirectionFlag.None;
        for (byte i = 0; 2 * i < IconSmoothSystem.Directions; i++)
        {
            if (layers[2 * i] is { } keys && keys.Overlaps(Mask))
                match |= (DirectionFlag)(1 << i);
        }

        var index = (byte)match;
        // Legacy cardinal states use north, south, east, west, instead of south, east, north, west.
        if (LegacyFrameOrder)
            index = (byte)(((index & 4) >> 2) | ((index & 3) << 1) | (index & 8));

        yield return new SpriteLayer(LayerKey, Base + index);
    }
}
