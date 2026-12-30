// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Weapons.Ranged.Components;
using Content.Trauma.Shared.Weapons.AmmoSelector;
using Content.Shared.Rounding;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Client.Weapons.Ranged; // Arcane

namespace Content.Trauma.Client.Weapons.Ranged;

public sealed partial class AmmoSelectorMagazineVisualizerSystem : VisualizerSystem<AmmoSelectorMagazineVisualsComponent> // Arcane-Edit: class > partial class
{
    // Arcane-Start
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AmmoSelectorMagazineVisualsComponent, GetMagazineVisualStateEvent>(OnGetVisualState);
    }

    private void OnGetVisualState(Entity<AmmoSelectorMagazineVisualsComponent> ent, ref GetMagazineVisualStateEvent args)
    {
        if (!AppearanceSystem.TryGetData<string>(ent.Owner, AmmoSelectorVisuals.Selected, out var selection) ||
            !ent.Comp.MagStates.TryGetValue(selection, out var state))
            return;

        var count = AppearanceSystem.TryGetData<int>(ent.Owner, AmmoVisuals.AmmoCount, out var current) ? current : 0;
        var capacity = AppearanceSystem.TryGetData<int>(ent.Owner, AmmoVisuals.AmmoMax, out var max) ? max : int.MaxValue;
        var step = GetChargeStep(ent.Comp, selection, count, capacity);
        args.State = new MagazineVisualState(selection, state, step, ent.Comp.ZeroVisible);
    }
    // Arcane-End

    protected override void OnAppearanceChange(EntityUid uid, AmmoSelectorMagazineVisualsComponent component, ref AppearanceChangeEvent args)
    {
        args.AppearanceData.TryGetValue(AmmoVisuals.AmmoCount, out var count);
        count ??= 0;
        args.AppearanceData.TryGetValue(AmmoVisuals.AmmoMax, out var capacity);
        capacity ??= int.MaxValue;

        if (!args.AppearanceData.TryGetValue(AmmoSelectorVisuals.Selected, out var selection))
            return;

        if (!component.MagStates.TryGetValue((string) selection, out var state))
        {
            Log.Error($"{ToPrettyString(uid)} cannot handle ammo selection {selection}.");
            return;
        }

        // Arcane-Start: Preserve mode-specific charge steps and allow presentation extensions.
        var step = GetChargeStep(component, (string)selection, (int)count, (int)capacity);
        var update = new MagazineVisualUpdateEvent(new MagazineVisualState((string)selection, state, step, component.ZeroVisible));
        RaiseLocalEvent(uid, ref update);
        if (update.Handled)
            return;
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
