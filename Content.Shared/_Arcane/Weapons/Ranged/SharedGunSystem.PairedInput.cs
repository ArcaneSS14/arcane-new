using Content.Goobstation.Common.HoloCigar;
using Content.Goobstation.Common.Weapons.Multishot;
using Content.Shared._Arcane.Weapons.Ranged;
using Content.Shared.Hands;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    private bool TryGetPairedGun(EntityUid user, Entity<GunComponent> gun, out Entity<GunComponent> other)
    {
        other = default;
        if (!_hands.IsHolding(user, gun.Owner))
            return false;

        var mastery = TryComp<TheManWhoSoldTheWorldComponent>(user, out var cigar) && cigar.Active;
        if (!mastery && !HasComp<MultishotComponent>(gun))
            return false;

        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (item == gun.Owner || !TryComp<GunComponent>(item, out var component) ||
                !mastery && !HasComp<MultishotComponent>(item))
                continue;

            other = (item, component);
            return true;
        }

        return false;
    }

    protected bool HasPairTrigger(EntityUid user)
        => TryComp<PairedGunInputComponent>(user, out var state) && state.TriggerHeld;

    protected bool HasPairBurst(EntityUid user)
        => TryComp<PairedGunInputComponent>(user, out var state) && IsPairBurstActive(user, state);

    private bool IsPairBurstActive(EntityUid user, PairedGunInputComponent state)
        => state.BurstGun is {} burst && _hands.IsHolding(user, burst) &&
           TryComp<GunComponent>(burst, out var gun) && gun.BurstActivated;

    private bool PairInputBlocked(EntityUid user, bool continuous)
        => TryComp<PairedGunInputComponent>(user, out var state) &&
           (IsPairBurstActive(user, state) || state.NextFire > Timing.CurTime || state.RequiresRelease && !continuous);

    protected bool CanShootFromInput(EntityUid user, Entity<GunComponent> gun, bool continuous)
    {
        if (_hands.IsHolding(user, gun.Owner) && PairInputBlocked(user, continuous))
            return false;

        if (!TryGetPairedGun(user, gun, out var other))
            return !gun.Comp.BurstActivated && CanShoot(gun.Comp);

        return !gun.Comp.BurstActivated && !other.Comp.BurstActivated &&
               (CanShoot(gun.Comp) || CanShoot(other.Comp));
    }

    private void ShootPairFromInput(EntityUid user, Entity<GunComponent> active, Entity<GunComponent> other,
        EntityCoordinates coordinates, EntityUid? target, bool continuous)
    {
        // A queue that started before the other gun was picked up must finish first.
        if (active.Comp.BurstActivated || other.Comp.BurstActivated)
            return;

        var state = EnsureComp<PairedGunInputComponent>(user);
        state.BurstGun = null; // No burst is active at this input boundary.
        state.TriggerHeld = true;
        var first = state.LastGun == active.Owner ? other : active;
        var second = first.Owner == active.Owner ? other : active;

        if (!TryShootPairTurn(user, first, second, state, coordinates, target, continuous))
            TryShootPairTurn(user, second, first, state, coordinates, target, continuous);

        Dirty(user, state);
    }

    private bool TryShootPairTurn(EntityUid user, Entity<GunComponent> gun, Entity<GunComponent> other,
        PairedGunInputComponent state, EntityCoordinates coordinates, EntityUid? target, bool continuous)
    {
        if (!_hands.IsHolding(user, gun.Owner) || !CanShoot(gun.Comp))
            return false;

        var comp = gun.Comp;
        var mode = comp.SelectedMode;
        var count = mode == SelectiveFire.Burst ? Math.Max(1, comp.ShotsPerBurstModified) : 1;
        var ownInterval = PairInterval(comp);
        var otherInterval = PairInterval(other.Comp);

        // The trigger latch belongs to the pair. A fresh turn must not inherit
        // this gun's counter from the preceding turn.
        comp.ShotCounter = 0;
        DirtyField(gun.AsNullable(), nameof(GunComponent.ShotCounter));
        comp.ShootCoordinates = coordinates;
        comp.Target = target;

        if (!AttemptShoot(user, gun))
            return false;

        if (continuous)
        {
            comp.ShotCounter = 0;
            DirtyField(gun.AsNullable(), nameof(GunComponent.ShotCounter));
        }

        state.LastGun = gun.Owner;
        state.RequiresRelease = !continuous && mode != SelectiveFire.FullAuto;
        state.BurstGun = comp.BurstActivated ? gun.Owner : null;

        // Preserve the actual native cycle, including every intra-burst step and
        // its final cooldown. A mixed pair can never use the faster average rate.
        var next = comp.NextFire;
        if (comp.BurstActivated)
        {
            var step = TimeSpan.FromSeconds(1f / comp.BurstFireRateModified);
            next += step * (count - comp.BurstShotsCount) + TimeSpan.FromSeconds(comp.BurstCooldownModified);
        }

        if (otherInterval > ownInterval)
        {
            var mixed = Timing.CurTime + otherInterval * count;
            if (mixed > next)
                next = mixed;
        }

        if (next > state.NextFire)
            state.NextFire = next;
        return true;
    }

    private static TimeSpan PairInterval(GunComponent gun)
    {
        if (gun.SelectedMode == SelectiveFire.Burst && gun.BurstFireRateModified > 0)
        {
            var count = Math.Max(1, gun.ShotsPerBurstModified);
            return TimeSpan.FromSeconds(1f / gun.BurstFireRateModified) +
                   TimeSpan.FromSeconds(gun.BurstCooldownModified) / count;

        }

        return gun.FireRateModified > 0 ? TimeSpan.FromSeconds(1f / gun.FireRateModified) : TimeSpan.Zero;
    }

    protected void ContinueBurst(EntityUid user, Entity<GunComponent> gun)
    {
        var paired = TryComp<PairedGunInputComponent>(user, out var state) && state.BurstGun == gun.Owner;
        if (!paired)
        {
            AttemptShoot(user, gun);
            return;
        }

        if (!_hands.IsHolding(user, gun.Owner))
            CancelPairBurst(gun);
        else if (!AttemptShoot(user, gun) && gun.Comp.BurstActivated && gun.Comp.NextFire <= Timing.CurTime)
            CancelPairBurst(gun);

        if (gun.Comp.BurstActivated)
            return;

        state!.BurstGun = null;
        if (gun.Comp.NextFire > state.NextFire)
            state.NextFire = gun.Comp.NextFire;
        Dirty(user, state);
    }

    private bool ReleasePairInput(EntityUid user)
    {
        if (!TryComp<PairedGunInputComponent>(user, out var state) || !state.TriggerHeld)
            return false;

        state.TriggerHeld = false;
        state.RequiresRelease = false;
        if (!IsPairBurstActive(user, state))
            state.BurstGun = null;
        Dirty(user, state);

        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (TryComp<GunComponent>(item, out var gun))
                StopShooting((item, gun));
        }
        return true;
    }

    private void OnPairedGunUnequipped(Entity<GunComponent> gun, ref GotUnequippedHandEvent args)
    {
        if (Timing.ApplyingState || !TryComp<PairedGunInputComponent>(args.User, out var state))
            return;

        if (state.LastGun == gun.Owner)
            state.LastGun = null;
        if (state.BurstGun == gun.Owner)
        {
            CancelPairBurst(gun);
            state.BurstGun = null;
        }

        // Do not carry a previously accepted trigger counter to the next owner.
        if (state.TriggerHeld)
            StopShooting(gun);
        Dirty(args.User, state);
    }

    private void CancelPairBurst(Entity<GunComponent> gun)
    {
        gun.Comp.BurstActivated = false;
        gun.Comp.BurstShotsCount = 0;
        gun.Comp.ShotCounter = 0;
        gun.Comp.ShootCoordinates = null;
        gun.Comp.Target = null;
        DirtyField(gun.AsNullable(), nameof(GunComponent.BurstActivated));
        DirtyField(gun.AsNullable(), nameof(GunComponent.BurstShotsCount));
        DirtyField(gun.AsNullable(), nameof(GunComponent.ShotCounter));
    }
}
