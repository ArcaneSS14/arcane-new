using Content.Arcane.Shared.EnvironmentThemes;
using Content.Client.Doors;
using Content.Client.IconSmoothing;
using Content.Client.IconSmoothing.Smoothings;
using Content.Shared.Doors.Components;

namespace Content.Arcane.Client.EnvironmentThemes;

/// <summary>
/// Keeps a themed secret door's wall disguise above its body and below other door overlays.
/// </summary>
public sealed partial class SecretDoorThemeVisualizerSystem : EntitySystem
{
    [Dependency] private IconSmoothSystem _iconSmooth = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private readonly Dictionary<EntityUid, EnvironmentThemeSecretDoorProfile> _profiles = [];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EnvironmentThemeBaselineComponent, AppearanceChangeEvent>(OnAppearanceChange, after: [typeof(DoorSystem)]);
        SubscribeLocalEvent<EnvironmentThemeBaselineComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnAppearanceChange(Entity<EnvironmentThemeBaselineComponent> entity, ref AppearanceChangeEvent args)
    {
        if (args.Sprite != null && _profiles.ContainsKey(entity))
            UpdateVisibility((entity.Owner, args.Sprite), ResolveDoorState(entity, args.Component));
    }

    private void OnShutdown(Entity<EnvironmentThemeBaselineComponent> entity, ref ComponentShutdown args)
    {
        _profiles.Remove(entity);
    }

    /// <summary>
    /// Applies or removes the disguise immediately, including when appearance data has not changed.
    /// </summary>
    public void RefreshSecretDoor(EntityUid uid, EnvironmentThemeSecretDoorProfile? profile)
    {
        var wasThemed = _profiles.ContainsKey(uid);
        if (profile == null && !wasThemed)
            return;

        if (!TryComp<IconSmoothComponent>(uid, out var smooth) || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        if (profile == null)
        {
            if (!_iconSmooth.TryReplaceSmoothingStates((uid, smooth, sprite), []))
                return;
            _profiles.Remove(uid);
            _sprite.LayerSetVisible((uid, sprite), DoorVisualLayers.Base, true);
            return;
        }

        ISpriteSmoothState[] states =
        [
            new CornerSpriteSmoothing
            {
                Base = profile.Base,
                LegacyFrameOrder = profile.LegacyFrameOrder,
                Mask = new(profile.Mask),
                RsiPath = profile.WallRsi,
                Index = 1,
            },
        ];
        if (!_iconSmooth.TryReplaceSmoothingStates((uid, smooth, sprite), states))
            return;

        _profiles[uid] = profile;
        UpdateVisibility((uid, sprite), ResolveDoorState(uid));
    }

    private DoorState ResolveDoorState(EntityUid uid, AppearanceComponent? appearance = null)
    {
        if (_appearance.TryGetData<DoorState>(uid, DoorVisuals.State, out var state, appearance))
            return state;

        return TryComp<DoorComponent>(uid, out var door) ? door.State : DoorState.Closed;
    }

    private void UpdateVisibility(Entity<SpriteComponent> entity, DoorState state)
    {
        var concealed = state is DoorState.Closed or DoorState.Welded;
        _sprite.LayerSetVisible(entity.AsNullable(), DoorVisualLayers.Base, !concealed);
        if (!TryComp<IconSmoothComponent>(entity, out var smooth))
            return;

        foreach (var definition in smooth.States)
        {
            foreach (var key in definition.EnumerateLayerKeys())
            {
                _sprite.LayerSetVisible(entity.AsNullable(), key, concealed);
            }
        }
    }
}
