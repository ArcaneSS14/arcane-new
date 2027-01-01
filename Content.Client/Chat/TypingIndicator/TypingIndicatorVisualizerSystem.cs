using Content.Shared.Chat.TypingIndicator;
using Robust.Client.GameObjects;
using Content.Shared.Inventory;

// Arcane-Start
using System.Numerics;
using Content.Shared.Ghost.Components;
using Robust.Client.Player;
// Arcane-End

namespace Content.Client.Chat.TypingIndicator;

public sealed partial class TypingIndicatorVisualizerSystem : VisualizerSystem<TypingIndicatorComponent>
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPlayerManager _player = default!; // Arcane

    // Arcane-Start
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TypingIndicatorComponent, TypingIndicatorRefreshEvent>(OnTypingVisualRefresh);
        _player.LocalPlayerAttached += RefreshGhostIndicators;
        _player.LocalPlayerDetached += RefreshGhostIndicators;
    }

    public override void Shutdown()
    {
        _player.LocalPlayerAttached -= RefreshGhostIndicators;
        _player.LocalPlayerDetached -= RefreshGhostIndicators;
        base.Shutdown();
    }

    private void OnTypingVisualRefresh(Entity<TypingIndicatorComponent> ent, ref TypingIndicatorRefreshEvent args)
        => RefreshIndicator(ent.Owner);

    private void RefreshIndicator(EntityUid uid)
    {
        if (HasComp<TypingIndicatorComponent>(uid) && TryComp<AppearanceComponent>(uid, out var appearance))
            AppearanceSystem.QueueUpdate(uid, appearance);
    }

    private void RefreshGhostIndicators(EntityUid playerEntity)
    {
        var query = EntityQueryEnumerator<GhostComponent, TypingIndicatorComponent, AppearanceComponent>();
        while (query.MoveNext(out var uid, out _, out _, out var appearance))
            AppearanceSystem.QueueUpdate(uid, appearance);
    }
    // Arcane-End

    // Arcane-Edit-Start: Render only the resolved presentation, including validated hologram state.
    protected override void OnAppearanceChange(EntityUid uid, TypingIndicatorComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite != null)
            RenderIndicator(uid, component, args.Sprite);
    }

    internal void RenderIndicator(EntityUid uid, TypingIndicatorComponent component, SpriteComponent sprite, Vector2? anchorOverride = null)
    {
        AppearanceSystem.TryGetData<TypingIndicatorState>(uid, TypingIndicatorVisuals.State, out var state);
        var layerExists = SpriteSystem.LayerMapTryGet((uid, sprite), TypingIndicatorLayers.Base, out var layer, false);
        if (state == TypingIndicatorState.None ||
            HasComp<GhostComponent>(uid) && !HasComp<GhostComponent>(_player.LocalEntity))
        {
            if (layerExists)
                SpriteSystem.LayerSetVisible((uid, sprite), layer, false);
            return;
        }

        var currentTypingIndicator = component.TypingIndicatorPrototype;

        if (AppearanceSystem.TryGetData<string>(uid, TypingIndicatorVisuals.Indicator, out var selected)
            && !string.IsNullOrEmpty(selected))
            currentTypingIndicator = selected;
        else
        {
            var evt = new BeforeShowTypingIndicatorEvent();
            if (TryComp<InventoryComponent>(uid, out var inventoryComp))
                _inventory.RelayEvent((uid, inventoryComp), ref evt);

            if (evt.GetMostRecentIndicator() is { } overrideIndicator)
                currentTypingIndicator = overrideIndicator;
        }

        if (!ProtoMan.Resolve(currentTypingIndicator, out var proto))
        {
            if (layerExists)
                SpriteSystem.LayerSetVisible((uid, sprite), layer, false);
            Log.Error($"Unknown typing indicator id: {currentTypingIndicator}");
            return;
        }

        if (!layerExists)
            layer = SpriteSystem.LayerMapReserve((uid, sprite), TypingIndicatorLayers.Base);

        SpriteSystem.LayerSetRsi((uid, sprite), layer, proto.SpritePath,
            state == TypingIndicatorState.Idle ? proto.IdleState : proto.TypingState);
        sprite.LayerSetShader(layer, proto.Shader);
        var offset = proto.Offset;
        if (proto.AnchorSide != TypingIndicatorAnchorSide.None)
        {
            var anchor = anchorOverride ?? component.BodyAnchor;
            offset += new Vector2(proto.AnchorSide == TypingIndicatorAnchorSide.Left ? -anchor.X : anchor.X, anchor.Y);
        }
        SpriteSystem.LayerSetOffset((uid, sprite), layer, offset);
        SpriteSystem.LayerSetVisible((uid, sprite), layer, true);
    }
    // Arcane-Edit-End
}
