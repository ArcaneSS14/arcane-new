using Content.Arcane.Shared.Weapons.Ranged.M82;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Item;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Timing.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Wieldable.Components;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Robust.Shared.GameStates;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Shared.Weapons.Ranged.Modular;

public sealed partial class ArcaneModularGunModesSystem : EntitySystem
{
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private UseDelaySystem _delay = default!;
    [Dependency] private RifleScopeSystem _scope = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ArcaneModularGunModesComponent, AmmoModeChangingEvent>(OnChanging);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, AmmoModeChangedEvent>(OnChanged);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, AttemptMeleeEvent>(OnMelee);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, GunRefreshModifiersEvent>(OnRefreshModifiers);
        SubscribeLocalEvent<AmmoSelectorComponent, AfterAutoHandleStateEvent>(OnSelectorState);
    }

    private void OnChanging(Entity<ArcaneModularGunModesComponent> ent, ref AmmoModeChangingEvent args)
    {
        if (!ent.Comp.Modes.ContainsKey(args.Selected))
        {
            args.Cancelled = true;
            return;
        }

        // Initial selection is immediate. Do not interrupt an accepted burst.
        if (args.Previous != null &&
            (_delay.IsDelayed(ent.Owner) ||
             TryComp<GunComponent>(ent, out var gun) && gun.BurstActivated))
            args.Cancelled = true;
    }

    private void OnChanged(Entity<ArcaneModularGunModesComponent> ent, ref AmmoModeChangedEvent args)
    {
        if (!ent.Comp.Modes.TryGetValue(args.Selected, out var mode))
            return;

        if (TryComp<GunComponent>(ent, out var gun))
        {
            gun.AvailableModes = mode.FireMode;
            gun.SelectedMode = mode.FireMode;
            DirtyField(ent.Owner, gun, nameof(GunComponent.AvailableModes));
            DirtyField(ent.Owner, gun, nameof(GunComponent.SelectedMode));
            DirtyField(ent.Owner, gun, nameof(GunComponent.FireRate));

            if (gun.UseKey == mode.BlockShooting)
            {
                gun.UseKey = !mode.BlockShooting;
                DirtyField(ent.Owner, gun, nameof(GunComponent.UseKey));
            }
        }

        if (TryComp<MeleeWeaponComponent>(ent, out var melee))
        {
            if (mode.MeleeDamage is { } damage)
            {
                melee.Damage = new DamageSpecifier(damage);
                DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.Damage));
                // The old input hold must not stick across a ranged/melee mode switch.
                if (melee.Attacking)
                {
                    melee.Attacking = false;
                    DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.Attacking));
                }
            }
            if (mode.MeleeHitSound is { } hitSound)
            {
                melee.HitSound = hitSound;
                DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.HitSound));
            }
            if (mode.MeleeAngle is { } angle)
            {
                melee.Angle = angle;
                DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.Angle));
            }
            if (mode.MeleeWideAnimationRotation is { } rotation)
            {
                melee.WideAnimationRotation = rotation;
                DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.WideAnimationRotation));
            }
            if (mode.MeleeAnimation is { } animation)
            {
                melee.Animation = animation;
                DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.Animation));
            }
        }

        var heldPrefix = mode.Prefix;
        if (TryComp<WieldableComponent>(ent, out var wieldable))
        {
            wieldable.WieldedInhandPrefix = $"{mode.Prefix}-wielded";
            wieldable.OldInhandPrefix = mode.Prefix;
            if (wieldable.Wielded)
                heldPrefix = wieldable.WieldedInhandPrefix;
            Dirty(ent.Owner, wieldable);
        }
        _item.SetHeldPrefix(ent, heldPrefix);
        _clothing.SetEquippedPrefix(ent, mode.Prefix);

        if (args.Previous != null && !mode.AllowScope)
            _scope.StopForModeChange(ent.Owner);

        if (args.Previous != null)
            _delay.TryResetDelay(ent.Owner);

        if (gun != null)
            _gun.RefreshModifiers((ent.Owner, gun));

        // The native selector scales cached counts. Refresh both the charge and the
        // next recharge threshold, then publish counts even if the float cache matches.
        if (TryComp<BatteryAmmoProviderComponent>(ent, out var battery))
        {
            if (_net.IsServer)
            {
                if (HasComp<BatteryComponent>(ent))
                    _battery.RefreshChargeRate(ent.Owner);
                else
                    _gun.UpdateShots((ent.Owner, battery));
            }

            battery.Shots = (int)battery.ShotsFloat;
            if (battery.CapacityFloat > 0)
                battery.Capacity = (int)battery.CapacityFloat;
            Dirty(ent.Owner, battery);
            _gun.UpdateAmmoCount(ent.Owner);

            if (TryComp<AppearanceComponent>(ent, out var appearance))
            {
                _appearance.SetData(ent, AmmoVisuals.HasAmmo, battery.Shots != 0, appearance);
                _appearance.SetData(ent, AmmoVisuals.IsFull, battery.Shots == battery.Capacity, appearance);
                _appearance.SetData(ent, AmmoVisuals.AmmoCount, battery.Shots, appearance);
                if (battery.Capacity > 0)
                    _appearance.SetData(ent, AmmoVisuals.AmmoMax, battery.Capacity, appearance);
            }
        }
    }

    private void OnShoot(Entity<ArcaneModularGunModesComponent> ent, ref ShotAttemptedEvent args)
    {
        if (_delay.IsDelayed(ent.Owner) ||
            TryComp<AmmoSelectorComponent>(ent, out var selector) &&
            ent.Comp.TryGetMode(selector, out var mode) && mode.BlockShooting)
            args.Cancel();
    }

    private void OnMelee(Entity<ArcaneModularGunModesComponent> ent, ref AttemptMeleeEvent args)
    {
        if (_delay.IsDelayed(ent.Owner))
            args.Cancelled = true;
    }

    private void OnRefreshModifiers(Entity<ArcaneModularGunModesComponent> ent, ref GunRefreshModifiersEvent args)
    {
        if (!TryComp<AmmoSelectorComponent>(ent, out var selector) ||
            !ent.Comp.TryGetMode(selector, out var mode))
            return;

        if (mode.ShotsPerBurst is { } count)
            args.ShotsPerBurst = count;
        if (mode.BurstFireRate is { } rate)
            args.BurstFireRate = rate;
        if (mode.BurstCooldown is { } cooldown)
            args.BurstCooldown = cooldown;
        args.MinAngle += mode.MinAngleBonus;
        args.MaxAngle += mode.MaxAngleBonus;
        args.ProjectileSpeed *= mode.ProjectileSpeedMultiplier;
    }

    // AmmoSelector networks only the selected ID. Restore non-networked provider
    // and gun base fields on state application without replaying switch effects.
    private void OnSelectorState(Entity<AmmoSelectorComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!TryComp<ArcaneModularGunModesComponent>(ent, out var modular) ||
            ent.Comp.CurrentlySelected is not { } selected ||
            !_prototypes.TryIndex(selected, out var proto))
            return;

        if (TryComp<BatteryAmmoProviderComponent>(ent, out var battery))
            battery.Prototype = proto.ProtoId;

        if (modular.TryGetMode(ent.Comp, out var mode) &&
            TryComp<WieldableComponent>(ent, out var wieldable))
            wieldable.OldInhandPrefix = mode.Prefix;

        if (!TryComp<GunComponent>(ent, out var gun))
            return;
        if ((proto.Flags & SelectableAmmoFlags.ChangeWeaponFireSound) != 0)
            _gun.SetSoundGunshot(gun, proto.SoundGunshot);
    }
}
