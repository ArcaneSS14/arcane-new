using Content.Client.DamageState;
using Content.Arcane.Shared.GuardShepherd;
using Content.Shared.Mobs;

namespace Content.Arcane.Client.GuardShepherd;

public sealed partial class GuardShepherdSittingVisualizerSystem : EntitySystem
{
    [Dependency] private readonly AppearanceSystem _appearance = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<GuardShepherdSittingComponent, AppearanceChangeEvent>(
            OnAppearanceChange, after: [typeof(DamageStateVisualizerSystem)]);
    }

    private void OnAppearanceChange(EntityUid uid, GuardShepherdSittingComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        if (_appearance.TryGetData<MobState>(uid, MobStateVisuals.State, out var state, args.Component) &&
            state != MobState.Alive)
            return;

        var isSitting = _appearance.TryGetData<bool>(uid, GuardShepherdSittingVisuals.Sitting, out var sitting, args.Component)
            && sitting;
        _sprite.LayerSetRsiState((uid, sprite), DamageStateVisualLayers.Base, isSitting ? "sit" : "stand");
    }
}
