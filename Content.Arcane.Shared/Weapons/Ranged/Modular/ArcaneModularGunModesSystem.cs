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
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Content.Trauma.Common.Weapons.AmmoSelector;
using Robust.Shared.Network;

namespace Content.Arcane.Shared.Weapons.Ranged.Modular;

public sealed partial class ArcaneModularGunModesSystem : EntitySystem
{
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedBatterySystem _battery = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private UseDelaySystem _delay = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ArcaneModularGunModesComponent, AmmoModeChangingEvent>(OnChanging);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, AmmoModeChangedEvent>(OnChanged);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, ShotAttemptedEvent>(OnShoot);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, AttemptMeleeEvent>(OnMelee);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, GunRefreshModifiersEvent>(OnRefreshModifiers);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, AmmoModeStateAppliedEvent>(OnModeStateApplied);
        SubscribeLocalEvent<ArcaneModularGunModesComponent, WieldedCursorScopeAttemptEvent>(OnScopeAttempt);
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

            if (gun.UseKey == mode.BlockShooting)
            {
                gun.UseKey = !mode.BlockShooting;
                DirtyField(ent.Owner, gun, nameof(GunComponent.UseKey));
            }
        }

        ModularGunMode? previousMode = null;
        if (args.Previous is { } previous)
            ent.Comp.Modes.TryGetValue(previous, out previousMode);
        if (TryComp<MeleeWeaponComponent>(ent, out var melee))
            ApplyMeleeMode(ent, melee, mode, previousMode);

        if (ent.Comp.RequiredScopeMode is { } required &&
            (args.Previous == required || args.Selected == required))
        {
            var ev = new WieldedCursorScopeChangedEvent();
            RaiseLocalEvent(ent.Owner, ref ev);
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

        if (args.Previous != null)
            _delay.TryResetDelay(ent.Owner);

        if (gun != null)
            _gun.RefreshModifiers((ent.Owner, gun));

        // Changing the mode's fire cost also changes the next recharge threshold.
        // RefreshChargeRate raises ChargeChangedEvent to recalculate that threshold.
        if (TryComp<BatteryAmmoProviderComponent>(ent, out var battery))
        {
            if (_net.IsServer)
            {
                if (HasComp<BatteryComponent>(ent))
                    _battery.RefreshChargeRate(ent.Owner);
                else
                    _gun.UpdateShots((ent.Owner, battery));
            }
        }
    }

    private void ApplyMeleeMode(Entity<ArcaneModularGunModesComponent> ent, MeleeWeaponComponent melee,
        ModularGunMode mode, ModularGunMode? previous)
    {
        // A client may first see the weapon in any mode, so recover its original profile
        // from the entity prototype rather than the current, already-modified melee state.
        if (ent.Comp.MeleeBaseline == null)
        {
            var baseline = MetaData(ent.Owner).EntityPrototype is { } prototype &&
                           prototype.TryGetComponent<MeleeWeaponComponent>(out var original, EntityManager.ComponentFactory)
                ? original
                : melee;
            ent.Comp.MeleeBaseline = ModularMeleeBaseline.From(baseline);
        }
        var defaults = ent.Comp.MeleeBaseline;

        // Suppress a held attack across any switch on a weapon with mode-specific melee damage.
        if (melee.Attacking && HasMeleeDamageOverride(ent.Comp))
        {
            melee.Attacking = false;
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.Attacking));
        }

        if (mode.MeleeDamage != null || previous?.MeleeDamage != null)
        {
            melee.Damage = new DamageSpecifier(mode.MeleeDamage ?? defaults.Damage);
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.Damage));
        }
        if (mode.MeleeHitSound != null || previous?.MeleeHitSound != null)
        {
            melee.HitSound = mode.MeleeHitSound ?? defaults.HitSound;
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.HitSound));
        }
        if (mode.MeleeAngle != null || previous?.MeleeAngle != null)
        {
            melee.Angle = mode.MeleeAngle ?? defaults.Angle;
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.Angle));
        }
        if (mode.MeleeWideAnimationRotation != null || previous?.MeleeWideAnimationRotation != null)
        {
            melee.WideAnimationRotation = mode.MeleeWideAnimationRotation ?? defaults.WideAnimationRotation;
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.WideAnimationRotation));
        }
        if (mode.MeleeAnimation != null || previous?.MeleeAnimation != null)
        {
            melee.Animation = mode.MeleeAnimation ?? defaults.Animation;
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.Animation));
        }
        if (mode.MeleeAnimationRotation != null || previous?.MeleeAnimationRotation != null)
        {
            melee.AnimationRotation = mode.MeleeAnimationRotation ?? defaults.AnimationRotation;
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.AnimationRotation));
        }
        if (mode.MeleeFlipAnimation != null || previous?.MeleeFlipAnimation != null)
        {
            melee.FlipAnimation = mode.MeleeFlipAnimation ?? defaults.FlipAnimation;
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.FlipAnimation));
        }
        if (mode.MeleeMissAnimation != null || previous?.MeleeMissAnimation != null)
        {
            melee.MissAnimation = mode.MeleeMissAnimation ?? defaults.MissAnimation;
            DirtyField(ent.Owner, melee, nameof(MeleeWeaponComponent.MissAnimation));
        }
    }

    private static bool HasMeleeDamageOverride(ArcaneModularGunModesComponent component)
    {
        foreach (var mode in component.Modes.Values)
        {
            if (mode.MeleeDamage != null)
                return true;
        }
        return false;
    }

    private void OnScopeAttempt(Entity<ArcaneModularGunModesComponent> ent, ref WieldedCursorScopeAttemptEvent args)
    {
        if (ent.Comp.RequiredScopeMode is { } required &&
            (!TryComp<AmmoSelectorComponent>(ent, out var selector) || selector.CurrentlySelected != required))
            args.Cancelled = true;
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

    private void OnModeStateApplied(Entity<ArcaneModularGunModesComponent> ent, ref AmmoModeStateAppliedEvent args)
    {
        if (ent.Comp.Modes.TryGetValue(args.Selected, out var mode) &&
            TryComp<WieldableComponent>(ent, out var wieldable))
            wieldable.OldInhandPrefix = mode.Prefix;
    }
}
