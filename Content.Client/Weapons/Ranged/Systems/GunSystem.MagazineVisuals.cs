using Content.Client.Weapons.Ranged.Components;
using Content.Shared.Rounding;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;

// Arcane-Start
using Content.Client.Items.Systems;
using Content.Shared.Hands;
using Content.Shared.Item;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Toggleable;
using Robust.Client.ResourceManagement;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
// Arcane-End

namespace Content.Client.Weapons.Ranged.Systems;

public sealed partial class GunSystem
{
    // Arcane-Start
    [Dependency] private ItemSystem _magazineItem = default!;
    [Dependency] private IResourceCache _magazineResources = default!;
    [Dependency] private SharedBatterySystem _magazineBattery = default!;
    // Arcane-End

    private void InitializeMagazineVisuals()
    {
        SubscribeLocalEvent<MagazineVisualsComponent, ComponentInit>(OnMagazineVisualsInit);
        SubscribeLocalEvent<MagazineVisualsComponent, AppearanceChangeEvent>(OnMagazineVisualsChange);
        // Arcane-Start
        SubscribeLocalEvent<MagazineVisualsComponent, GetInhandVisualsEvent>(OnMagazineInhandVisuals,
            after: [typeof(ItemSystem)]);
        // Arcane-End
    }

    private void OnMagazineVisualsInit(Entity<MagazineVisualsComponent> ent, ref ComponentInit args)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite)) return;

        if (_sprite.LayerMapTryGet((ent, sprite), GunVisualLayers.Mag, out _, false))
        {
            _sprite.LayerSetRsiState((ent, sprite), GunVisualLayers.Mag, $"{ent.Comp.MagState}-{ent.Comp.MagSteps - 1}");
            _sprite.LayerSetVisible((ent, sprite), GunVisualLayers.Mag, false);
        }

        if (_sprite.LayerMapTryGet((ent, sprite), GunVisualLayers.MagUnshaded, out _, false))
        {
            _sprite.LayerSetRsiState((ent, sprite), GunVisualLayers.MagUnshaded, $"{ent.Comp.MagState}-unshaded-{ent.Comp.MagSteps - 1}");
            _sprite.LayerSetVisible((ent, sprite), GunVisualLayers.MagUnshaded, false);
        }
    }

    private void OnMagazineVisualsChange(Entity<MagazineVisualsComponent> ent, ref AppearanceChangeEvent args)
    {
        // tl;dr
        // 1.If no mag then hide it OR
        // 2. If step 0 isn't visible then hide it (mag or unshaded)
        // 3. Otherwise just do mag / unshaded as is
        var sprite = args.Sprite;

        if (sprite == null) return;

        if (!args.AppearanceData.TryGetValue(AmmoVisuals.MagLoaded, out var magloaded) ||
            magloaded is true)
        {
            if (!args.AppearanceData.TryGetValue(AmmoVisuals.AmmoMax, out var capacity))
            {
                capacity = ent.Comp.MagSteps;
            }

            if (!args.AppearanceData.TryGetValue(AmmoVisuals.AmmoCount, out var current))
            {
                current = ent.Comp.MagSteps;
            }

            var step = ContentHelpers.RoundToLevels((int)current, (int)capacity, ent.Comp.MagSteps);

            if (ent.Comp.ZeroNoAmmo && step == 0 && (int) current > 0) // Goobstation
                step = Math.Min(1, ent.Comp.MagSteps - 1);

            // Arcane-Start
            if (ent.Comp.BatteryStateVisuals)
            {
                BatteryState? batteryState = args.AppearanceData.TryGetValue(BatteryVisuals.State, out var data)
                    && data is BatteryState value
                    ? value
                    : null;

                // A battery starting partially charged may not have emitted a state transition yet.
                if (batteryState is null)
                {
                    var (charge, maxCharge) = _magazineBattery.GetCharge(ent.Owner);
                    if (maxCharge > 0f)
                        batteryState = charge <= 0f ? BatteryState.Empty
                            : charge >= maxCharge ? BatteryState.Full : BatteryState.Neither;
                }

                step = batteryState switch
                {
                    BatteryState.Empty => 0,
                    BatteryState.Neither => ent.Comp.MagSteps / 2,
                    BatteryState.Full => ent.Comp.MagSteps - 1,
                    _ => step,
                };
            }

            UpdateToggleableChargeVisual(ent, sprite, step);
            UpdateInhandChargeStep(ent, step == 0 && !ent.Comp.ZeroVisible ? null : step);
            // Arcane-End

            if (step == 0 && !ent.Comp.ZeroVisible)
            {
                if (_sprite.LayerMapTryGet((ent, sprite), GunVisualLayers.Mag, out _, false))
                {
                    _sprite.LayerSetVisible((ent, sprite), GunVisualLayers.Mag, false);
                }

                if (_sprite.LayerMapTryGet((ent, sprite), GunVisualLayers.MagUnshaded, out _, false))
                {
                    _sprite.LayerSetVisible((ent, sprite), GunVisualLayers.MagUnshaded, false);
                }

                return;
            }

            if (_sprite.LayerMapTryGet((ent, sprite), GunVisualLayers.Mag, out _, false))
            {
                _sprite.LayerSetVisible((ent, sprite), GunVisualLayers.Mag, true);
                _sprite.LayerSetRsiState((ent, sprite), GunVisualLayers.Mag, $"{ent.Comp.MagState}-{step}");
            }

            if (_sprite.LayerMapTryGet((ent, sprite), GunVisualLayers.MagUnshaded, out _, false))
            {
                _sprite.LayerSetVisible((ent, sprite), GunVisualLayers.MagUnshaded, true);
                _sprite.LayerSetRsiState((ent, sprite), GunVisualLayers.MagUnshaded, $"{ent.Comp.MagState}-unshaded-{step}");
            }
        }
        else
        {
            // Arcane-Start
            UpdateToggleableChargeVisual(ent, sprite, null);
            UpdateInhandChargeStep(ent, null);
            // Arcane-End
            if (_sprite.LayerMapTryGet((ent, sprite), GunVisualLayers.Mag, out _, false))
            {
                _sprite.LayerSetVisible((ent, sprite), GunVisualLayers.Mag, false);
            }

            if (_sprite.LayerMapTryGet((ent, sprite), GunVisualLayers.MagUnshaded, out _, false))
            {
                _sprite.LayerSetVisible((ent, sprite), GunVisualLayers.MagUnshaded, false);
            }
        }
    }

    // Arcane-Start
    private void UpdateToggleableChargeVisual(Entity<MagazineVisualsComponent> ent, SpriteComponent sprite, int? step)
    {
        if (ent.Comp.ToggleableChargeState is not { } state ||
            !_sprite.LayerMapTryGet((ent, sprite), state, out _, false))
            return;

        // Missing appearance data keeps the loaded prototype preview intact.
        var present = !Appearance.TryGetData<bool>(ent.Owner, ToggleableVisuals.Enabled, out var enabled) || enabled;
        _sprite.LayerSetVisible((ent, sprite), state, present && step is > 0);
    }

    private void UpdateInhandChargeStep(Entity<MagazineVisualsComponent> ent, int? step)
    {
        if (!ent.Comp.InhandChargeVisuals || ent.Comp.InhandChargeStep == step)
            return;

        ent.Comp.InhandChargeStep = step;
        _magazineItem.VisualsChanged(ent.Owner);
    }

    private void OnMagazineInhandVisuals(EntityUid uid, MagazineVisualsComponent component, GetInhandVisualsEvent args)
    {
        if (!component.InhandChargeVisuals || component.MagState is not { } state || args.Layers.Count == 0)
            return;

        var side = args.Location.ToString().ToLowerInvariant();
        if (side is not ("left" or "right"))
            return;

        if (component.InhandChargeStep is { } step)
        {
            var overlayState = $"{state}-unshaded-{step}-inhand-{side}";

            // Prefix-specific art is optional; existing unprefixed overlays remain valid.
            if (TryComp<ItemComponent>(uid, out var item) && item.HeldPrefix is { } prefix)
            {
                var preferredState = $"{state}-unshaded-{step}-{prefix}-inhand-{side}";
                var rsi = TryComp<SpriteComponent>(uid, out var sprite) ? sprite.BaseRSI : null;
                if (item.RsiPath is { } path)
                    rsi = _magazineResources.TryGetResource<RSIResource>(SpriteSpecifierSerializer.TextureRoot / path, out var resource)
                        ? resource.RSI
                        : null;

                if (rsi?.TryGetState(preferredState, out _) == true)
                    overlayState = preferredState;
            }

            args.Layers.Add(($"inhand-{side}-arcane-charge", new PrototypeLayerData
            {
                State = overlayState,
                Shader = "unshaded",
            }));
        }

        if (component.ToggleableChargeState is not { } chargeState ||
            !Appearance.TryGetData<bool>(uid, ToggleableVisuals.Enabled, out var present) || !present)
            return;

        // The gray and emissive variants share geometry, so do not stack them.
        var charged = component.InhandChargeStep is > 0;
        args.Layers.Add(($"inhand-{side}-arcane-toggle-charge", new PrototypeLayerData
        {
            State = charged ? $"{chargeState}-inhand-{side}" : $"{chargeState}-empty-inhand-{side}",
            Shader = charged ? "unshaded" : string.Empty,
        }));
    }
    // Arcane-End
}
