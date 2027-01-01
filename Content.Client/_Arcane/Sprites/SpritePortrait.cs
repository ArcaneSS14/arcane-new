using Robust.Client.GameObjects;
using Robust.Shared.Map;

namespace Content.Client.Sprites;

/// <summary>
/// A private sprite snapshot for one portrait. The source keeps its own layer order.
/// </summary>
internal sealed class SpritePortrait
{
    private EntityUid? _copy;

    public EntityUid Capture(IEntityManager entities, Entity<SpriteComponent> source, Direction direction)
    {
        if (_copy is not { } copy || entities.Deleted(copy))
        {
            copy = entities.Spawn(null, MapCoordinates.Nullspace);
            _copy = copy;
        }

        var sprite = entities.EnsureComponent<SpriteComponent>(copy);
        entities.System<SpriteSystem>().CopySprite(source.AsNullable(), (copy, sprite));
        var ev = new DirectionalSpriteCopiedEvent((copy, sprite), direction);
        entities.EventBus.RaiseLocalEvent(source.Owner, ref ev);
        return copy;
    }

    public void Clear(IEntityManager entities)
    {
        if (_copy is not { } copy)
            return;

        _copy = null;
        if (!entities.Deleted(copy))
            entities.DeleteEntity(copy);
    }
}
