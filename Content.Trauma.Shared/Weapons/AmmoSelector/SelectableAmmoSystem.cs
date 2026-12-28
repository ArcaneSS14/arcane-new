// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common.Changeling;
using Content.Shared.Examine;
using Content.Shared.Popups;
using Content.Shared.Toggleable;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Content.Trauma.Shared.Wizard.UserInterface;
using Robust.Shared.Audio.Systems;
// Arcane-Start
using Content.Shared.Interaction.Events;
using Content.Shared.Wieldable;
using Robust.Shared.GameStates;
// Arcane-End

namespace Content.Trauma.Shared.Weapons.AmmoSelector;

public sealed partial class SelectableAmmoSystem : CommonSelectableAmmoSystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private ActivatableUiUserWhitelistSystem _activatableUiWhitelist = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AmmoSelectorComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<AmmoSelectorComponent, AmmoSelectedMessage>(OnMessage);
        SubscribeLocalEvent<AmmoSelectorComponent, UseInHandEvent>(OnUseInHand, after: [typeof(SharedWieldableSystem)]); // Arcane
        SubscribeLocalEvent<AmmoSelectorComponent, ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<AmmoSelectorComponent, AfterAutoHandleStateEvent>(OnSelectorState); // Arcane
    }

    private void OnExamine(Entity<AmmoSelectorComponent> ent, ref ExaminedEvent args)
    {
        var name = GetProviderProtoName(ent);
        if (name == null)
            return;

        args.PushMarkup(Loc.GetString("ammo-selector-examine-mode", ("mode", name)));
    }

    private void OnMapInit(Entity<AmmoSelectorComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Prototypes.Count > 0)
            TrySetProto(ent, ent.Comp.Prototypes.First());
    }

    private void OnMessage(Entity<AmmoSelectorComponent> ent, ref AmmoSelectedMessage args)
    {
        SelectForUser(ent, args.ProtoId, args.Actor); // Arcane-Edit: Share mode selection with the in-hand action.
    }

    // Arcane-Start
    private void OnSelectorState(Entity<AmmoSelectorComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.CurrentlySelected is not { } selected || !ProtoMan.TryIndex(selected, out var mode))
            return;

        // Battery fire cost is networked; only restore locally derived fields.
        SetProviderProto(ent, mode, updateBatteryFireCost: false);
        if (ShouldSetSound(mode) && TryComp<GunComponent>(ent, out var gun))
            _gun.SetSoundGunshot(gun, mode.SoundGunshot);

        var ev = new AmmoModeStateAppliedEvent(selected);
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnUseInHand(Entity<AmmoSelectorComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !ent.Comp.CycleOnUse || ent.Comp.Prototypes.Count < 2)
            return;

        args.Handled = true;
        var index = ent.Comp.CurrentlySelected is { } current ? ent.Comp.Prototypes.IndexOf(current) : -1;
        var next = ent.Comp.Prototypes[(index + 1) % ent.Comp.Prototypes.Count];
        SelectForUser(ent, next, args.User);
    }

    private void SelectForUser(Entity<AmmoSelectorComponent> ent, ProtoId<SelectableAmmoPrototype> proto, EntityUid user)
    {
        if (!_activatableUiWhitelist.CheckWhitelist(ent, user))
            return;

        if (!ent.Comp.Prototypes.Contains(proto) || !TrySetProto(ent, proto))
            return;

        var name = GetProviderProtoName(ent);
        if (name != null)
            _popup.PopupEntity(Loc.GetString("mode-selected", ("mode", name)), ent, user);
        _audio.PlayPredicted(ent.Comp.SoundSelect, ent, user);
    }
    // Arcane-End

    public override bool TrySetProto(Entity<AmmoSelectorComponent> ent, ProtoId<SelectableAmmoPrototype> proto)
    {
        if (!ProtoMan.Resolve(proto, out var index))
            return false;

        // Arcane-Start: Allow opt-in mode-specific validation.
        var previous = ent.Comp.CurrentlySelected;
        var changed = previous != proto;
        if (changed)
        {
            var attempt = new AmmoModeChangingEvent(previous, proto);
            RaiseLocalEvent(ent, ref attempt);
            if (attempt.Cancelled)
                return false;
        }

        // Arcane-End
        if (!SetProviderProto(ent, index))
            return false;

        ent.Comp.CurrentlySelected = index;

        var setSound = ShouldSetSound(index);
        var setFireRate = ShouldSetFireRate(index);
        if ((setSound || setFireRate) && TryComp(ent, out GunComponent? gun))
        {
            if (setSound)
                _gun.SetSoundGunshot(gun, index.SoundGunshot);
            // Arcane-Edit-Start: Include the base fire rate in incremental gun snapshots.
            if (setFireRate && !gun.FireRate.Equals(index.FireRate))
            {
                _gun.SetFireRate(gun, index.FireRate);
                DirtyField(ent.Owner, gun, nameof(GunComponent.FireRate));
            }
            // Arcane-Edit-End

            _gun.RefreshModifiers((ent.Owner, gun));
        }

        if (index.Color != null && TryComp(ent, out AppearanceComponent? appearance))
            _appearance.SetData(ent, ToggleableVisuals.Color, index.Color, appearance);
        _appearance.SetData(ent, AmmoSelectorVisuals.Selected, proto.Id);

        Dirty(ent);
        // Arcane-Start
        if (changed)
        {
            var ev = new AmmoModeChangedEvent(previous, proto);
            RaiseLocalEvent(ent, ref ev);
        }
        // Arcane-End
        return true;
    }

    private string? GetProviderProtoName(EntityUid uid)
    {
        // Arcane-Start
        if (TryComp<AmmoSelectorComponent>(uid, out var selector) &&
            selector.CurrentlySelected is { } selected && ProtoMan.Resolve(selected, out var mode) &&
            mode.ModeName is { } name)
            return Loc.GetString(name);
        // Arcane-End

        // TODO: fuck you, event
        if (TryComp(uid, out BasicEntityAmmoProviderComponent? basic) && basic.Proto != null)
            return ProtoMan.Resolve(basic.Proto, out var index) ? index.Name : null;

        if (TryComp(uid, out BatteryAmmoProviderComponent? battery))
            return ProtoMan.Resolve(battery.Prototype, out var index) ? index.Name : null;

        if (TryComp(uid, out ChangelingChemicalsAmmoProviderComponent? chemicals))
            return ProtoMan.Resolve(chemicals.Proto, out var index) ? index.Name : null;

        // Add more providers if needed

        return null;
    }

    private bool SetProviderProto(EntityUid uid, SelectableAmmoPrototype proto, bool updateBatteryFireCost = true) // Arcane-Edit: SetProviderProto(uid, proto) > SetProviderProto(uid, proto, updateBatteryFireCost)
    {
        if (TryComp(uid, out BasicEntityAmmoProviderComponent? basic))
        {
            basic.Proto = proto.ProtoId;
            return true;
        }

        // this entire system makes me want to sob but im not touching this shit more than i have to
        // kys whoever wrote this, fucker
        if (TryComp(uid, out BatteryAmmoProviderComponent? battery))
        {
            battery.Prototype = proto.ProtoId;
            if (!updateBatteryFireCost || !ShouldSetFireCost(proto)) // Arcane-Edit: !ShouldSetFireCost(proto) > !updateBatteryFireCost || !ShouldSetFireCost(proto)
                return true;

            // Arcane-Edit-Start: Refresh cached shots and charge visuals from the battery when changing fire cost.
            battery.FireCost = proto.FireCost;
            Dirty(uid, battery);
            _gun.UpdateShots((uid, battery));
            // Arcane-Edit-End
            return true;
        }

        if (TryComp(uid, out ChangelingChemicalsAmmoProviderComponent? chemicals))
        {
            chemicals.Proto = proto.ProtoId;
            if (!ShouldSetFireCost(proto))
                return true;
            chemicals.FireCost = proto.FireCost;
            return true;
        }

        // Add more providers if needed
        // kys

        return false;
    }

    private bool ShouldSetFireCost(SelectableAmmoPrototype proto)
    {
        return (proto.Flags & SelectableAmmoFlags.ChangeWeaponFireCost) != 0;
    }

    private bool ShouldSetSound(SelectableAmmoPrototype proto)
    {
        return (proto.Flags & SelectableAmmoFlags.ChangeWeaponFireSound) != 0;
    }

    private bool ShouldSetFireRate(SelectableAmmoPrototype proto)
    {
        return (proto.Flags & SelectableAmmoFlags.ChangeWeaponFireRate) != 0;
    }
}

[Serializable, NetSerializable]
public enum AmmoSelectorVisuals : byte
{
    Selected
}
