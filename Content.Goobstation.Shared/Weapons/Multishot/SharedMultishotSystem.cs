// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common.Weapons.Multishot;
using Content.Goobstation.Shared.Weapons.MissChance;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
// Arcane-Start
using Content.Goobstation.Common.HoloCigar;
using Content.Shared.Mech.Components;
// Arcane-End

namespace Content.Goobstation.Shared.Weapons.Multishot;

public sealed partial class SharedMultishotSystem : EntitySystem
{
    [Dependency] private SharedCombatModeSystem _combatMode = default!;
    [Dependency] private SharedGunSystem _gun = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MissChanceSystem _miss = default!;

    public override void Initialize()
    {
        base.Initialize();

        // Arcane-Edit-Start: All held guns can be affected by a cigar.
        SubscribeLocalEvent<GunComponent, GotEquippedHandEvent>(OnEquipWeapon);
        SubscribeLocalEvent<GunComponent, GotUnequippedHandEvent>(OnUnequipWeapon);
        // Arcane-Edit-End
        SubscribeLocalEvent<MultishotComponent, GunRefreshModifiersEvent>(OnRefreshModifiers);
        SubscribeLocalEvent<MultishotComponent, AmmoShotEvent>(OnAmmoShot);
        SubscribeLocalEvent<MultishotComponent, ExaminedEvent>(OnExamined);
        SubscribeAllEvent<RequestShootEvent>(OnRequestShoot);
    }

    private void OnRequestShoot(RequestShootEvent msg, EntitySessionEventArgs args)
    {
        // Arcane-Edit-Start: Resolve the same active held gun as the normal input path.
        if (args.SenderSession.AttachedEntity is not { } user ||
            !_combatMode.IsInCombatMode(user) ||
            HasComp<MechPilotComponent>(user) ||
            !_gun.TryGetGun(user, out var active) ||
            !_hands.IsHolding(user, active.Owner) ||
            !CanMultishot(active.Owner, HasMastery(user)))
            return;

        var guns = GetMultishotGuns(user);
        var shootCoords = GetCoordinates(msg.Coordinates);
        var target = GetEntity(msg.Target);

        foreach (var gun in guns)
        {
            if (!_hands.IsHolding(user, gun.Owner) || !CanMultishot(gun.Owner, HasMastery(user)))
                continue;

            var comp = gun.Comp;
            if (comp.Target == null || !comp.BurstActivated || !comp.LockOnTargetBurst)
                comp.Target = target;

            _gun.AttemptShoot(user, gun, shootCoords, comp.Target);
            if (msg.Continuous)
                comp.ShotCounter = 0;
        }
        // Arcane-Edit-End
    }

    private void OnAmmoShot(EntityUid uid, MultishotComponent comp, ref AmmoShotEvent args)
    {
        if (!comp.MultishotAffected || HolderHasMastery(uid)) // Arcane-Edit: Skip the paired penalty for the cigar wearer.
            return;

        args.FiredProjectiles.ForEach(ent => _miss.ApplyMissChance(ent, comp.MissChance));
    }

    private void OnRefreshModifiers(EntityUid uid, MultishotComponent comp, ref GunRefreshModifiersEvent args)
    {
        if (!comp.MultishotAffected || HolderHasMastery(uid)) // Arcane-Edit: Skip the paired penalty for the cigar wearer.
            return;

        args.MaxAngle = args.MaxAngle * comp.SpreadMultiplier + Angle.FromDegrees(comp.SpreadAddition);
        args.MinAngle = args.MinAngle * comp.SpreadMultiplier + Angle.FromDegrees(comp.SpreadAddition);
    }

    // Arcane-Edit-Start: Derive the effect from current ownership rather than changing gun prototype fields.
    private void OnEquipWeapon(Entity<GunComponent> weapon, ref GotEquippedHandEvent args)
    {
        RefreshHeldGuns(args.User);
    }

    private void OnUnequipWeapon(Entity<GunComponent> weapon, ref GotUnequippedHandEvent args)
    {
        if (TryComp<MultishotComponent>(weapon.Owner, out var multishot) && multishot.MultishotAffected)
        {
            multishot.MultishotAffected = false;
            Dirty(weapon.Owner, multishot);
        }

        _gun.RefreshModifiers((weapon.Owner, weapon.Comp));
        RefreshHeldGuns(args.User);
    }

    public void RefreshHeldGuns(EntityUid user)
    {
        var affected = GetMultishotGuns(user).Count >= 2;

        foreach (var item in _hands.EnumerateHeld(user))
        {
            if (!TryComp<GunComponent>(item, out var gun))
                continue;

            if (TryComp<MultishotComponent>(item, out var multishot) &&
                multishot.MultishotAffected != affected)
            {
                multishot.MultishotAffected = affected;
                Dirty(item, multishot);
            }

            // Refresh even cigar-only guns so the wield bonus disappears on removal.
            _gun.RefreshModifiers((item, gun), user);
        }
    }

    private bool HasMastery(EntityUid user)
        => TryComp<TheManWhoSoldTheWorldComponent>(user, out var cigar) && cigar.Active;

    private bool HolderHasMastery(EntityUid item)
        => _hands.IsHeld(item, out var user) && HasMastery(user.Value);

    private bool CanMultishot(EntityUid gun, bool mastery)
        => mastery || HasComp<MultishotComponent>(gun);
    // Arcane-Edit-End

    private void OnExamined(Entity<MultishotComponent> ent, ref ExaminedEvent args)
    {
        var message = new FormattedMessage();
        var chance = (MathF.Round((HolderHasMastery(ent.Owner) ? 0f : ent.Comp.MissChance) * 100f)).ToString(); // Arcane-Edit: effective miss chance
        message.AddText(Loc.GetString(ent.Comp.ExamineMessage, ("chance", chance)));
        args.PushMessage(message);
    }

    /// <summary>
    /// Return list of guns in hands
    /// </summary>
    // Arcane-Edit-Start: Cigar-only guns participate without gaining a temporary component.
    private List<Entity<GunComponent>> GetMultishotGuns(EntityUid entity)
    {
        var mastery = HasMastery(entity);
        var result = new List<Entity<GunComponent>>();
        foreach (var item in _hands.EnumerateHeld(entity))
        {
            if (TryComp<GunComponent>(item, out var gun) && CanMultishot(item, mastery))
                result.Add((item, gun));
        }

        return result;
    }
    // Arcane-Edit-End
}
