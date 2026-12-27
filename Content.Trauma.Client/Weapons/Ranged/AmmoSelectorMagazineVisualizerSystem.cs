// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Weapons.Ranged.Components;
using Content.Trauma.Shared.Weapons.AmmoSelector;
using Content.Shared.Rounding;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Trauma.Client.Weapons.Ranged;

public sealed partial class AmmoSelectorMagazineVisualizerSystem : VisualizerSystem<AmmoSelectorMagazineVisualsComponent> // Arcane-Edit: class > partial class
{
    protected override void OnAppearanceChange(EntityUid uid, AmmoSelectorMagazineVisualsComponent component, ref AppearanceChangeEvent args)
    {
        args.AppearanceData.TryGetValue(AmmoVisuals.AmmoCount, out var count);
        count ??= 0;
        args.AppearanceData.TryGetValue(AmmoVisuals.AmmoMax, out var capacity);
        capacity ??= int.MaxValue;

        if (!args.AppearanceData.TryGetValue(AmmoSelectorVisuals.Selected, out var selection))
            return;

        // Arcane-Start
        if (UpdateSwitchAnimation(uid, component, (string)selection))
            return;
        // Arcane-End

        if (!component.MagStates.TryGetValue((string) selection, out var state))
        {
            Log.Error($"{ToPrettyString(uid)} cannot handle ammo selection {selection}.");
            return;
        }

        // Arcane-Start: Preserve the original charge segment count for each mode and refresh opt-in held overlays.
        var step = GetChargeStep(component, (string)selection, (int)count, (int)capacity);
        UpdateChargeVisuals(uid, component, state, step);
        // Arcane-End

        // have to check if the layers exist because otherwise it will throw error logs
        // we handle both mag and mag unshaded layers because a gun could have a magazine with unshaded glowy bits and both layers would coexist
        var mag = SpriteSystem.LayerMapTryGet(uid, GunVisualLayers.Mag, out _, false);
        var magUnshaded = SpriteSystem.LayerMapTryGet(uid, GunVisualLayers.MagUnshaded, out _, false);

        if (step == 0 && !component.ZeroVisible)
        {
            if (mag)
                SpriteSystem.LayerSetVisible(uid, GunVisualLayers.Mag, false);
            if (magUnshaded)
                SpriteSystem.LayerSetVisible(uid, GunVisualLayers.MagUnshaded, false);
            return;
        }

        if (mag)
        {
            var fullStateMag = $"{state}-{step}";
            SpriteSystem.LayerSetVisible(uid, GunVisualLayers.Mag, true);
            SpriteSystem.LayerSetRsiState(uid, GunVisualLayers.Mag, fullStateMag);
        }

        if (magUnshaded)
        {
            var fullStateMagUnshaded = $"{state}-unshaded-{step}";
            SpriteSystem.LayerSetVisible(uid, GunVisualLayers.MagUnshaded, true);
            SpriteSystem.LayerSetRsiState(uid, GunVisualLayers.MagUnshaded, fullStateMagUnshaded);
        }
    }

    // Arcane-Start
    private static int GetChargeStep(AmmoSelectorMagazineVisualsComponent component, string selection, int count, int capacity)
    {
        var levels = component.ModeSteps.TryGetValue(selection, out var modeSteps)
            ? modeSteps
            : component.MagSteps;
        return ContentHelpers.RoundToLevels(count, capacity, levels);
    }
    // Arcane-End
}
