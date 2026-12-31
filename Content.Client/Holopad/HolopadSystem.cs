using Content.Client.Graphics;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.Holopad;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;
using System.Linq;
using System.Numerics;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

// Arcane-Start
using Content.Client.Chat.TypingIndicator;
using Content.Client.Sprites;
// Arcane-End

namespace Content.Client.Holopad;

public sealed partial class HolopadSystem : SharedHolopadSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private TypingIndicatorVisualizerSystem _typingIndicators = default!; // Arcane

    // Arcane-Edit-Start: Remove the separate client typing packet path.
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HolopadHologramComponent, ComponentStartup>(OnComponentStartup);
        SubscribeLocalEvent<HolopadHologramComponent, BeforePostShaderRenderEvent>(OnShaderRender);
    }
    // Arcane-Edit-End

    private void OnComponentStartup(Entity<HolopadHologramComponent> entity, ref ComponentStartup ev)
    {
        UpdateHologramSprite(entity, entity.Comp.LinkedEntity);
    }

    private void OnShaderRender(Entity<HolopadHologramComponent> entity, ref BeforePostShaderRenderEvent ev)
    {
        if (ev.Id != ContentPostShaderIds.Holopad)
            return;

        UpdateHologramSprite(entity, entity.Comp.LinkedEntity, ev.Shader);
    }

    // Arcane-Edit-Start: Draw the hologram's own validated speech state instead of forwarding source typing.
    private void UpdateHologramTyping(EntityUid hologram, SpriteComponent hologramSprite, Vector2? bodyAnchor)
    {
        // Never forward the source's transient typing layer via a public sprite copy.
        if (_sprite.LayerMapTryGet((hologram, hologramSprite), TypingIndicatorLayers.Base, out var typingLayer, false))
            _sprite.LayerSetVisible((hologram, hologramSprite), typingLayer, false);

        if (TryComp<TypingIndicatorComponent>(hologram, out var typing))
            _typingIndicators.RenderIndicator(hologram, typing, hologramSprite, bodyAnchor);
    }
    // Arcane-Edit-End

    private void UpdateHologramSprite(EntityUid hologram, EntityUid? target, ShaderInstance? shader = null)
    {
        // Get required components
        if (!TryComp<SpriteComponent>(hologram, out var hologramSprite) ||
            !TryComp<HolopadHologramComponent>(hologram, out var holopadhologram))
            return;

        // Arcane-Start
        Vector2? bodyAnchor = null;
        (RSI Rsi, RSI.StateId State, float Time)? previousTyping = null;
        if (_sprite.TryGetLayer((hologram, hologramSprite), TypingIndicatorLayers.Base, out var oldTypingLayer, false) &&
            oldTypingLayer.Visible && oldTypingLayer.ActualRsi is { } oldRsi &&
            oldRsi.TryGetState(oldTypingLayer.State, out var oldState) && oldState.IsAnimated)
        {
            previousTyping = (oldRsi, oldTypingLayer.State, oldTypingLayer.AnimationTime);
        }
        // Arcane-End

        // Remove all sprite layers
        for (var i = hologramSprite.AllLayers.Count() - 1; i >= 0; i--)
            _sprite.RemoveLayer((hologram, hologramSprite), i);

        if (TryComp<SpriteComponent>(target, out var targetSprite))
        {
            // Use the target's holographic avatar (if available)
            if (TryComp<HolographicAvatarComponent>(target, out var targetAvatar) &&
                targetAvatar.LayerData != null)
            {
                for (var i = 0; i < targetAvatar.LayerData.Length; i++)
                {
                    _sprite.AddLayer((hologram, hologramSprite), targetAvatar.LayerData[i], i);
                }
            }

            // Otherwise copy the target's current physical appearance
            else
            {
                _sprite.CopySprite((target.Value, targetSprite), (hologram, hologramSprite));
                // Arcane-Start
                if (TryComp<TypingIndicatorComponent>(target.Value, out var sourceTyping))
                    bodyAnchor = sourceTyping.BodyAnchor;

                // The copy keeps the source layer order; hide the transient typing layer even before
                // the front-facing adjustments, independently of copied layer-map metadata.
                if (_sprite.LayerMapTryGet((target.Value, targetSprite), TypingIndicatorLayers.Base, out var sourceTypingLayer, false) &&
                    _sprite.TryGetLayer((hologram, hologramSprite), sourceTypingLayer, out _, false))
                    _sprite.LayerSetVisible((hologram, hologramSprite), sourceTypingLayer, false);

                var copied = new FrontFacingSpriteCopiedEvent((hologram, hologramSprite));
                RaiseLocalEvent(target.Value, ref copied);
                // Arcane-End
            }
        }

        // There is no target, display a default sprite instead (if available)
        else
        {
            if (string.IsNullOrEmpty(holopadhologram.RsiPath) || string.IsNullOrEmpty(holopadhologram.RsiState))
                return;

            var layer = new PrototypeLayerData
            {
                RsiPath = holopadhologram.RsiPath,
                State = holopadhologram.RsiState
            };

            _sprite.AddLayer((hologram, hologramSprite), layer, null);
        }

        // Arcane-Start
        UpdateHologramTyping(hologram, hologramSprite, bodyAnchor);
        // The hologram is rebuilt every render. Restore its own phase only if the visual did not change.
        if (previousTyping is { } previous &&
            _sprite.TryGetLayer((hologram, hologramSprite), TypingIndicatorLayers.Base, out var currentTypingLayer, false) &&
            currentTypingLayer.Visible && currentTypingLayer.ActualRsi == previous.Rsi && currentTypingLayer.State == previous.State)
        {
            _sprite.LayerSetAnimationTime(currentTypingLayer, previous.Time);
        }
        // Arcane-End

        // Override specific values
        _sprite.SetColor((hologram, hologramSprite), Color.White);
        _sprite.SetOffset((hologram, hologramSprite), holopadhologram.Offset);
        _sprite.SetDrawDepth((hologram, hologramSprite), (int)DrawDepth.Mobs);
        hologramSprite.NoRotation = true;
        hologramSprite.DirectionOverride = Direction.South;
        hologramSprite.EnableDirectionOverride = true;

        // Remove shading from all layers (except displacement maps)
        for (var i = 0; i < hologramSprite.AllLayers.Count(); i++)
        {
            if (_sprite.TryGetLayer((hologram, hologramSprite), i, out var layer, false) && layer.ShaderPrototype != "DisplacedDraw")
                hologramSprite.LayerSetShader(i, "unshaded");
        }

        UpdateHologramShader(hologram, hologramSprite, holopadhologram, shader);
    }

    private void UpdateHologramShader(
        EntityUid uid,
        SpriteComponent sprite,
        HolopadHologramComponent holopadHologram,
        ShaderInstance? shader = null)
    {
        // Find the texture height of the largest layer
        float texHeight = sprite.AllLayers.Max(x => x.PixelSize.Y);

        var instance = shader ?? ProtoMan.Index<ShaderPrototype>(holopadHologram.ShaderName).InstanceUnique();
        instance.SetParameter("color1", new Vector3(holopadHologram.Color1.R, holopadHologram.Color1.G, holopadHologram.Color1.B));
        instance.SetParameter("color2", new Vector3(holopadHologram.Color2.R, holopadHologram.Color2.G, holopadHologram.Color2.B));
        instance.SetParameter("alpha", holopadHologram.Alpha);
        instance.SetParameter("intensity", holopadHologram.Intensity);
        instance.SetParameter("texHeight", texHeight);
        instance.SetParameter("t", (float)_timing.CurTime.TotalSeconds * holopadHologram.ScrollRate);

        _sprite.SetPostShader((uid, sprite), new SpriteComponent.PostShaderArgs(ContentPostShaderIds.Holopad, instance)
        {
            RaiseShaderEvent = true,
            Before = ContentPostShaderIds.BeforeOutlines,
        });
    }
}
