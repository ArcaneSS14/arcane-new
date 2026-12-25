// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Weapons.Multishot;
using Content.Goobstation.Shared.Weapons.MissChance;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Goobstation.Common.HoloCigar; // Arcane

namespace Content.Goobstation.Shared.Weapons.Multishot;

public sealed partial class SharedMultishotSystem : EntitySystem
{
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
        _gun.OnPairedGunUnequipped(weapon, args.User); // Arcane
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
