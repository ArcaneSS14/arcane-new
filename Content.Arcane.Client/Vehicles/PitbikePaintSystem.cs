using Content.Arcane.Shared.Vehicles;
using Robust.Client.GameObjects;

namespace Content.Arcane.Client.Vehicles;

public sealed partial class PitbikePaintSystem : EntitySystem
{
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PitbikeComponent, AppearanceChangeEvent>(OnAppearanceChanged);
    }

    private void OnAppearanceChanged(Entity<PitbikeComponent> bike, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite
            || !_appearance.TryGetData<Color>(bike.Owner, PitbikePaintVisuals.Color, out var color, args.Component)
            || !_sprite.LayerMapTryGet((bike.Owner, sprite), PitbikePaintLayer.Bodywork, out var layer, false))
            return;

        _sprite.LayerSetColor((bike.Owner, sprite), layer, color);
    }
}
