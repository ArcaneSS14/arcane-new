// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client.Weapons.Ranged.Systems;
using Content.Trauma.Shared.Weapons.Ranged.Components;
using Content.Trauma.Shared.Weapons.Ranged.Systems;
using Content.Shared.PowerCell.Components; // Arcane

namespace Content.Trauma.Client.Weapons.Ranged;

public sealed class MultiMagazineGunSystem : SharedMultiMagazineGunSystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MultiMagazineAmmoProviderComponent, GunSystem.UpdateAmmoCounterEvent>(OnMagazineAmmoUpdate);
        SubscribeLocalEvent<MultiMagazineAmmoProviderComponent, GunSystem.AmmoCounterControlEvent>(OnMagazineControl);
    }

    private void OnMagazineAmmoUpdate(Entity<MultiMagazineAmmoProviderComponent> ent,
        ref GunSystem.UpdateAmmoCounterEvent args)
    {
        // Arcane-Start: Hide only the resource that was removed while the HUD stays open.
        var magazines = GetMagazineEntities(ent);
        if (TryComp<PowerCellSlotComponent>(ent, out var powerCell) &&
            magazines.TryGetValue(powerCell.CellSlotId, out var cell))
        {
            if (args.Control is GunSystem.BoxesStatusControl)
                args.Control.Visible = cell.HasValue;
            else if (args.Control is GunSystem.DefaultStatusControl)
                args.Control.Visible = magazines.Any(entry => entry.Key != powerCell.CellSlotId && entry.Value.HasValue);
        }
        // Arcane-End

        foreach (var (slot, magEnt) in magazines) // Arcane-Edit: GetMagazineEntities(ent) > magazines
        {
            if (magEnt is not { } uid)
                continue;

            if (ent.Comp.Slots[slot] is { } multiplier)
            {
                var ev = new GunSystem.UpdateAmmoCounterEvent
                {
                    FireCostMultiplier = multiplier,
                    Control = args.Control,
                };

                RaiseLocalEvent(uid, ev);
                continue;
            }

            RaiseLocalEvent(uid, args);
        }
    }

    private void OnMagazineControl(Entity<MultiMagazineAmmoProviderComponent> ent,
        ref GunSystem.AmmoCounterControlEvent args)
    {
        var list = GetMagazineEntities(ent).Values.ToList();
        foreach (var magEnt in list)
        {
            if (magEnt is { } uid)
                RaiseLocalEvent(uid, args);
        }

        // Arcane-Start: Reserve the native battery readout even if the gun was picked up without its cell.
        if (TryComp<PowerCellSlotComponent>(ent, out var powerCell) &&
            ent.Comp.Slots.ContainsKey(powerCell.CellSlotId) &&
            !args.Controls.Any(control => control is GunSystem.BoxesStatusControl))
        {
            args.Control = new GunSystem.BoxesStatusControl();
        }
        // Arcane-End

        if (args.Controls.Count < list.Count)
            args.Control = new GunSystem.DefaultStatusControl(); // Add it if there is default one missing
    }
}
