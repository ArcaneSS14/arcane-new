using Content.Client.Clothing;
using Content.Client.Items.Systems;
using Content.Client.Weapons.Ranged;
using Content.Client.Weapons.Ranged.Components;
using Content.Shared.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Hands;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Timing.Systems;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Content.Trauma.Shared.Weapons.AmmoSelector;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.GameStates;
using Robust.Shared.Animations;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Weapons.Ranged;

public sealed partial class AmmoSelectorMagazineOverlaySystem : EntitySystem
{
    private const string SwitchLayer = "arcane-modular-switch";
    private const string SwitchAnimation = "ammo-selector-switch";

    [Dependency] private AnimationPlayerSystem _animations = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ItemSystem _items = default!;
    [Dependency] private UseDelaySystem _delay = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AmmoSelectorMagazineOverlayComponent, MagazineVisualUpdateEvent>(OnVisualUpdate);
        SubscribeLocalEvent<AmmoSelectorMagazineOverlayComponent, AnimationCompletedEvent>(OnSwitchComplete);
        SubscribeLocalEvent<AmmoSelectorMagazineOverlayComponent, ReenteredPvsEvent>(OnSwitchReenteredPvs);
        SubscribeLocalEvent<AmmoSelectorMagazineOverlayComponent, GetInhandVisualsEvent>(OnSwitchInhand,
            after: new[] { typeof(ItemSystem) });
        SubscribeLocalEvent<AmmoSelectorMagazineOverlayComponent, GetEquipmentVisualsEvent>(OnSwitchEquipped,
            after: new[] { typeof(ClientClothingSystem) });
    }

    private void OnVisualUpdate(Entity<AmmoSelectorMagazineOverlayComponent> ent, ref MagazineVisualUpdateEvent args)
    {
        if (UpdateSwitchAnimation(ent.Owner, ent.Comp, args.State.Mode))
        {
            args.Handled = true;
            return;
        }
        UpdateChargeVisuals(ent.Owner, ent.Comp, args.State);
    }

    private bool UpdateSwitchAnimation(EntityUid uid, AmmoSelectorMagazineOverlayComponent component, string selection)
    {
        if (component.SwitchAnimationPrefix is not { } prefix || !_sprite.LayerMapTryGet(uid, SwitchLayer, out _, false))
            return false;

        if (component.PreviousSwitchSelection == selection)
        {
            if (component.SwitchAnimating &&
                (!_delay.TryGetDelayInfo(uid, out var activeDelay) || activeDelay.EndTime <= _timing.CurTime))
                _animations.Stop(uid, null, SwitchAnimation);

            return component.SwitchAnimating;
        }

        var previous = component.PreviousSwitchSelection;
        component.PreviousSwitchSelection = selection;
        if (component.SwitchAnimating)
            _animations.Stop(uid, null, SwitchAnimation);

        // The first appearance snapshot is not a switch. Reuse the authoritative cooldown
        // for later changes and don't replay a switch that already finished outside the PVS.
        if (previous == null || !_delay.TryGetDelayInfo(uid, out var delay))
            return false;

        var remaining = delay.EndTime - _timing.CurTime;
        if (remaining <= TimeSpan.Zero)
            return false;

        var track = new AnimationTrackSpriteFlick { LayerKey = SwitchLayer };
        var firstPhaseRemaining = remaining - delay.Length / 2;
        if (firstPhaseRemaining > TimeSpan.Zero)
        {
            track.KeyFrames.Add(new AnimationTrackSpriteFlick.KeyFrame($"{prefix}-on", 0));
            track.KeyFrames.Add(new AnimationTrackSpriteFlick.KeyFrame($"{prefix}-off", (float)firstPhaseRemaining.TotalSeconds));
        }
        else
        {
            track.KeyFrames.Add(new AnimationTrackSpriteFlick.KeyFrame($"{prefix}-off", 0));
        }

        var animation = new Animation { Length = remaining, AnimationTracks = { track } };
        var switchSounds = new AnimationTrackPlaySound();
        var phaseTime = Math.Max(0, (float)firstPhaseRemaining.TotalSeconds);
        var endTime = phaseTime;
        if (phaseTime > 0 && component.SwitchStartSound is { } startSound)
            switchSounds.KeyFrames.Add(SoundFrame(startSound, 0));
        if (component.SwitchEndSound is { } endSound)
            switchSounds.KeyFrames.Add(SoundFrame(endSound, endTime));
        if (switchSounds.KeyFrames.Count != 0)
            animation.AnimationTracks.Add(switchSounds);

        // The donor's blade-mode sound coincides with the closing transformation.
        if (component.SwitchExitSounds.TryGetValue(previous, out var exitSound))
            animation.AnimationTracks.Add(new AnimationTrackPlaySound { KeyFrames = { SoundFrame(exitSound, endTime) } });
        if (component.SwitchEnterSounds.TryGetValue(selection, out var enterSound))
            animation.AnimationTracks.Add(new AnimationTrackPlaySound { KeyFrames = { SoundFrame(enterSound, endTime) } });

        component.SwitchAnimating = true;
        SetSwitchLayers(uid, true);
        _animations.Play(uid, animation, SwitchAnimation);
        _items.VisualsChanged(uid);
        return true;
    }

    private AnimationTrackPlaySound.KeyFrame SoundFrame(SoundSpecifier sound, float time)
        => new(_audio.ResolveSound(sound), time, () => sound.Params);

    private void OnSwitchReenteredPvs(Entity<AmmoSelectorMagazineOverlayComponent> ent, ref ReenteredPvsEvent args)
    {
        if (ent.Comp.SwitchAnimationPrefix == null)
            return;

        // The current selection is a snapshot, not an observed switch. The active delay may be from wielding.
        _appearance.TryGetData<string>(ent.Owner, AmmoSelectorVisuals.Selected, out var selection);
        ent.Comp.PreviousSwitchSelection = selection;

        // A detached entity's client animation was paused. Do not resume its stale
        // transform sounds or animation when the current snapshot arrives.
        if (ent.Comp.SwitchAnimating)
            _animations.Stop(ent.Owner, null, SwitchAnimation);
    }

    private void OnSwitchComplete(EntityUid uid, AmmoSelectorMagazineOverlayComponent component, AnimationCompletedEvent args)
    {
        if (args.Key != SwitchAnimation || !component.SwitchAnimating)
            return;

        component.SwitchAnimating = false;
        if (TerminatingOrDeleted(uid))
            return;

        SetSwitchLayers(uid, false);
        if (TryComp<AppearanceComponent>(uid, out var appearance))
            _appearance.QueueUpdate(uid, appearance);
        _items.VisualsChanged(uid);
    }

    private void SetSwitchLayers(EntityUid uid, bool switching)
    {
        _sprite.LayerSetVisible(uid, SwitchLayer, switching);
        if (_sprite.LayerMapTryGet(uid, GunVisualLayers.Base, out _, false))
            _sprite.LayerSetVisible(uid, GunVisualLayers.Base, !switching);
        if (!switching)
            return; // The ordinary magazine visualizer restores the charge layer from current appearance data.
        if (_sprite.LayerMapTryGet(uid, GunVisualLayers.Mag, out _, false))
            _sprite.LayerSetVisible(uid, GunVisualLayers.Mag, false);
        if (_sprite.LayerMapTryGet(uid, GunVisualLayers.MagUnshaded, out _, false))
            _sprite.LayerSetVisible(uid, GunVisualLayers.MagUnshaded, false);
    }

    private Color GetChargeColor(EntityUid uid, AmmoSelectorMagazineOverlayComponent component, int step)
        => component.TintChargeFromAmmoSelection && step > 0 &&
           _appearance.TryGetData<Color>(uid, ToggleableVisuals.Color, out var color)
            ? color
            : Color.White;

    private static bool ShouldShowCharge(AmmoSelectorMagazineOverlayComponent component, MagazineVisualState visual)
        => component.ChargeVisualMaxStep is { } maxStep && visual.Step <= maxStep &&
           (visual.Step != 0 || visual.ZeroVisible);

    private void UpdateChargeVisuals(EntityUid uid, AmmoSelectorMagazineOverlayComponent component, MagazineVisualState visual)
    {
        if (!component.TintChargeFromAmmoSelection && component.ChargeVisualMaxStep == null)
            return;

        var color = GetChargeColor(uid, component, visual.Step);
        if (component.TintChargeFromAmmoSelection &&
            _sprite.LayerMapTryGet(uid, GunVisualLayers.MagUnshaded, out _, false))
            _sprite.LayerSetColor(uid, GunVisualLayers.MagUnshaded, color);

        if (component.ChargeVisualMaxStep == null)
            return;

        var overlay = ShouldShowCharge(component, visual) ? $"{visual.State}-{visual.Step}" : null;
        if (overlay == component.ChargeVisualState && color == component.ChargeVisualColor)
            return;

        component.ChargeVisualState = overlay;
        component.ChargeVisualColor = color;
        _items.VisualsChanged(uid);
    }

    private (string State, int Step, Color Color)? GetChargeVisual(EntityUid uid, AmmoSelectorMagazineOverlayComponent component)
    {
        if (component.ChargeVisualMaxStep == null)
            return null;

        var ev = new GetMagazineVisualStateEvent();
        RaiseLocalEvent(uid, ref ev);
        if (ev.State is not { } visual || !ShouldShowCharge(component, visual))
            return null;
        return (visual.State, visual.Step, GetChargeColor(uid, component, visual.Step));
    }

    private static void AddChargeLayers(
        AmmoSelectorMagazineOverlayComponent component,
        List<(string, PrototypeLayerData)> layers,
        string key, string suffix, (string State, int Step, Color Color) visual,
        string? rsi = null, Vector2? scale = null)
    {
        if (visual.Step == 0 && component.ChargeZeroUnderlay)
        {
            layers.Add(($"{key}-housing", new PrototypeLayerData
            {
                RsiPath = rsi,
                State = $"{visual.State}-dark-0-{suffix}",
                Shader = string.Empty,
                Scale = scale,
            }));
        }

        layers.Add((key, new PrototypeLayerData
        {
            RsiPath = rsi,
            State = $"{visual.State}-unshaded-{visual.Step}-{suffix}",
            Shader = "unshaded",
            Color = visual.Color,
            Scale = scale,
        }));
    }

    private void AddInhandChargeVisual(EntityUid uid, AmmoSelectorMagazineOverlayComponent component, GetInhandVisualsEvent args)
    {
        if (args.Layers.Count == 0 || GetChargeVisual(uid, component) is not { } visual)
            return;

        var side = args.Location.ToString().ToLowerInvariant();
        if (side is not ("left" or "right"))
            return;

        var suffix = $"inhand-{side}";
        if (TryComp<WieldableComponent>(uid, out var wieldable) && wieldable.Wielded)
            suffix = $"wielded-{suffix}";

        AddChargeLayers(component, args.Layers, $"inhand-{side}-arcane-charge", suffix, visual);
    }

    private void AddEquippedChargeVisual(EntityUid uid, AmmoSelectorMagazineOverlayComponent component, GetEquipmentVisualsEvent args)
    {
        if (args.Layers.Count == 0 || !component.EquippedChargeSlots.Contains(args.Slot) ||
            !TryComp<ClothingComponent>(uid, out var clothing) || clothing.RsiPath == null ||
            GetChargeVisual(uid, component) is not { } visual)
            return;

        AddChargeLayers(component, args.Layers, $"{args.Slot}-arcane-charge", "equipped", visual,
            clothing.RsiPath, clothing.Scale);
    }

    private void OnSwitchInhand(EntityUid uid, AmmoSelectorMagazineOverlayComponent component, GetInhandVisualsEvent args)
    {
        if (!component.SwitchAnimating)
        {
            AddInhandChargeVisual(uid, component, args);
            return;
        }

        if (component.SwitchAnimationPrefix is not { } prefix || !TryComp<ItemComponent>(uid, out var item))
            return;
        if (TryComp<WieldableComponent>(uid, out var wieldable) && wieldable.Wielded)
            prefix += "-wielded";
        var suffix = $"inhand-{args.Location.ToString().ToLowerInvariant()}";
        ReplaceSwitchLayer(args.Layers, item.RsiPath, suffix, $"{prefix}-{suffix}");
    }

    private void OnSwitchEquipped(Entity<AmmoSelectorMagazineOverlayComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (!ent.Comp.SwitchAnimating)
        {
            AddEquippedChargeVisual(ent.Owner, ent.Comp, args);
            return;
        }

        if (ent.Comp.SwitchAnimationPrefix is not { } prefix ||
            !TryComp<ClothingComponent>(ent, out var clothing) ||
            !ClientClothingSystem.TemporarySlotMap.TryGetValue(args.Slot, out var slot))
            return;
        var suffix = $"equipped-{slot}";
        ReplaceSwitchLayer(args.Layers, clothing.RsiPath, suffix, $"{prefix}-{suffix}");
    }

    private void ReplaceSwitchLayer(List<(string, PrototypeLayerData)> layers, string? rsi, string suffix, string state)
    {
        // Replace only the native item's mode art, not any other sprite layers contributed by other systems.
        for (var i = 0; i < layers.Count; i++)
        {
            var (key, layer) = layers[i];
            if (rsi == null || (layer.RsiPath != rsi && layer.RsiPath != $"/Textures/{rsi}") ||
                layer.State?.EndsWith(suffix, StringComparison.Ordinal) != true)
                continue;
            PrototypeLayerData replacement = new();
            _serialization.CopyTo(layer, ref replacement, notNullableOverride: true);
            replacement.State = state;
            layers[i] = (key, replacement);
        }
    }
}
