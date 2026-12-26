using Content.Arcane.Shared.PDA;
using Content.Client.Clothing.Systems;
using Content.Client.PDA;
using Content.Shared.PDA;
using Robust.Client.GameObjects;

namespace Content.Arcane.Client.PDA;

/// <summary>
/// Applies <see cref="PdaSkinPrototype"/> sprites, window border colors, and screen states.
/// </summary>
public sealed partial class PdaSkinSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    private const string FlashlightState = "light_overlay";
    private const string IdLightState = "id_overlay";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PdaScreenComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<PdaScreenComponent, AppearanceChangeEvent>(OnAppearanceChange, after: [typeof(PdaVisualizerSystem)]);
        SubscribeLocalEvent<PdaScreenComponent, ChameleonSpriteUpdatedEvent>(OnChameleonSpriteUpdated);
    }

    private void OnStartup(Entity<PdaScreenComponent> ent, ref ComponentStartup args)
    {
        if (MetaData(ent).EntityPrototype is not { } proto)
            return;

        ApplySpriteSkin(ent, proto);
        ApplyBorderTheme(ent, proto);
    }

    /// <summary>
    /// A disguise copies its whole sprite over this one, so the skin and border theme of the disguise go on top again.
    /// </summary>
    private void OnChameleonSpriteUpdated(Entity<PdaScreenComponent> ent, ref ChameleonSpriteUpdatedEvent args)
    {
        ApplySpriteSkin(ent, args.Disguise);
        ApplyBorderTheme(ent, args.Disguise);
    }

    private void ApplySpriteSkin(Entity<PdaScreenComponent> ent, EntityPrototype proto)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite) || GetSkin(proto, forTheme: false) is not { } skin)
            return;

        var spriteEnt = (ent.Owner, sprite);

        // Already skinned: the disguise had no sprite to copy over the layers.
        if (_sprite.LayerMapTryGet(spriteEnt, PdaScreenLayers.Screen, out _, false))
            return;

        if (!_sprite.LayerMapTryGet(spriteEnt, PdaVisualizerSystem.PdaVisualLayers.Base, out var baseIndex, false))
            return;

        // The PDA visualizer keeps setting the PDA type state on the base layer, so it stays on its own RSI and gets hidden.
        _sprite.LayerSetVisible(spriteEnt, baseIndex, false);

        var index = baseIndex + 1;
        _sprite.AddRsiLayer(spriteEnt, skin.BaseState, skin.Sprite, index);
        _sprite.LayerSetColor(spriteEnt, index, skin.BaseColor ?? Color.White);
        index++;

        foreach (var layer in skin.Layers)
        {
            _sprite.AddRsiLayer(spriteEnt, layer.State, skin.Sprite, index);
            _sprite.LayerSetColor(spriteEnt, index, layer.Color ?? Color.White);
            index++;
        }

        _sprite.AddRsiLayer(spriteEnt, ent.Comp.OffState, skin.Sprite, index);
        _sprite.LayerMapSet(spriteEnt, PdaScreenLayers.Screen, index);

        // Wide PDAs use other overlay states; the skin RSI only has the regular ones.
        if (_sprite.LayerMapTryGet(spriteEnt, PdaVisualizerSystem.PdaVisualLayers.Flashlight, out var flashlight, false))
            _sprite.LayerSetRsi(spriteEnt, flashlight, skin.Sprite, FlashlightState);
        if (_sprite.LayerMapTryGet(spriteEnt, PdaVisualizerSystem.PdaVisualLayers.IdLight, out var idLight, false))
            _sprite.LayerSetRsi(spriteEnt, idLight, skin.Sprite, IdLightState);

        if (TryComp<AppearanceComponent>(ent, out var appearance))
            UpdateScreen(ent, sprite, appearance);
    }

    private void ApplyBorderTheme(Entity<PdaScreenComponent> ent, EntityPrototype proto)
    {
        if (GetSkin(proto, forTheme: true) is not { } skin)
        {
            RefreshOpenPda(ent);
            return;
        }

        var border = EnsureComp<PdaBorderColorComponent>(ent);

        if (skin.BorderColor is { } borderColor)
            border.BorderColor = borderColor.ToHex();
        if (skin.AccentColor is { } accentColor)
            border.AccentVColor = accentColor.ToHex();
        if (skin.AccentVColor is not null)
            border.AccentVColor = NormalizeOptionalHex(skin.AccentVColor);
        if (skin.AccentHColor is not null)
            border.AccentHColor = NormalizeOptionalHex(skin.AccentHColor);
        if (skin.AccentEdgeColor is not null)
            border.AccentEdgeColor = NormalizeOptionalHex(skin.AccentEdgeColor);
        if (skin.InterfaceColor is not null)
            border.InterfaceColor = NormalizeOptionalHex(skin.InterfaceColor);
        if (skin.TextColor is not null)
            border.TextColor = NormalizeOptionalHex(skin.TextColor);
        if (skin.AccentOverlays is not null)
            border.AccentOverlays = [.. skin.AccentOverlays];

        RefreshOpenPda(ent);
    }

    private void RefreshOpenPda(EntityUid uid)
    {
        if (_ui.TryGetOpenUi<PdaBoundUserInterface>(uid, PdaUiKey.Key, out var bui))
            bui.RefreshTheme();
    }

    private static string? NormalizeOptionalHex(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private void OnAppearanceChange(Entity<PdaScreenComponent> ent, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        UpdateScreen(ent, sprite, args.Component);
    }

    private void UpdateScreen(Entity<PdaScreenComponent> ent, SpriteComponent sprite, AppearanceComponent appearance)
    {
        if (!_appearance.TryGetData<string>(ent, PdaScreenVisuals.State, out var state, appearance)
            || !_sprite.LayerMapTryGet((ent, sprite), PdaScreenLayers.Screen, out var screen, false))
            return;

        _sprite.LayerSetRsiState((ent, sprite), screen, state);
    }

    /// <summary>
    /// The skin for this PDA's prototype or its closest parent matching the requested mode.
    /// </summary>
    private PdaSkinPrototype? GetSkin(EntityPrototype proto, bool forTheme)
    {
        if (_proto.TryIndex<PdaSkinPrototype>(proto.ID, out var skin)
            && (forTheme ? skin.HasBorderTheme : skin.ApplySprite))
            return skin;

        foreach (var parent in _proto.EnumerateAllParents<EntityPrototype>(proto.ID))
        {
            if (_proto.TryIndex(parent.id, out skin)
                && (forTheme ? skin.HasBorderTheme : skin.ApplySprite))
                return skin;
        }

        return null;
    }
}
