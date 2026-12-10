// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
// Arcane-Start
using System.Linq;
using Robust.Shared.Network;
// Arcane-End

namespace Content.Shared.Projectiles;

public abstract partial class SharedProjectileSystem
{
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> GunCanAimShooterTag = "GunCanAimShooter";

    // Arcane-Start
    [Dependency] private INetManager _net = default!;

    private void InitializeReferenceCleanup()
    {
        SubscribeLocalEvent<ProjectileComponent, ComponentStartup>(OnReferenceStartup);
        SubscribeLocalEvent<ProjectileComponent, ComponentShutdown>(OnReferenceShutdown);
        SubscribeLocalEvent<ProjectileReferenceCleanupComponent, EntityTerminatingEvent>(OnReferenceTerminating);
    }

    private void OnReferenceStartup(Entity<ProjectileComponent> ent, ref ComponentStartup args)
    {
        if (!_net.IsServer)
            return;

        var comp = ent.Comp;
        comp.WasShot |= comp.Weapon != null;
        if (TerminatingOrDeleted(comp.Shooter))
            comp.Shooter = null;
        if (TerminatingOrDeleted(comp.Weapon))
            comp.Weapon = null;
        if (TerminatingOrDeleted(comp.OriginalShooter))
            comp.OriginalShooter = null;
        comp.IgnoredEntities.RemoveAll(target => TerminatingOrDeleted(target));
        LinkReference(ent, comp.Shooter);
        LinkReference(ent, comp.Weapon);
        LinkReference(ent, comp.OriginalShooter);
        foreach (var target in comp.IgnoredEntities)
            LinkReference(ent, target);
        Dirty(ent);
    }

    private void OnReferenceShutdown(Entity<ProjectileComponent> ent, ref ComponentShutdown args)
    {
        ResetReferences(ent, ent.Comp, dirty: false);
    }

    private void OnReferenceTerminating(Entity<ProjectileReferenceCleanupComponent> ent, ref EntityTerminatingEvent args)
    {
        foreach (var uid in ent.Comp.Projectiles.ToArray())
        {
            if (TerminatingOrDeleted(uid) || !TryComp<ProjectileComponent>(uid, out var comp))
                continue;

            if (comp.Shooter == ent.Owner)
                comp.Shooter = null;
            if (comp.Weapon == ent.Owner)
                comp.Weapon = null;
            if (comp.OriginalShooter == ent.Owner)
                comp.OriginalShooter = null;
            comp.IgnoredEntities.RemoveAll(target => target == ent.Owner);
            Dirty(uid, comp);
        }
    }

    private void LinkReference(EntityUid projectile, EntityUid? target)
    {
        if (_net.IsServer && !TerminatingOrDeleted(projectile) && target != null && !TerminatingOrDeleted(target))
            EnsureComp<ProjectileReferenceCleanupComponent>(target.Value).Projectiles.Add(projectile);
    }

    private void UnlinkReference(EntityUid projectile, ProjectileComponent comp, EntityUid? target)
    {
        if (!_net.IsServer || target == null || TerminatingOrDeleted(target) ||
            comp.Shooter == target || comp.Weapon == target || comp.OriginalShooter == target ||
            comp.IgnoredEntities.Contains(target.Value) ||
            !TryComp<ProjectileReferenceCleanupComponent>(target, out var cleanup))
            return;

        cleanup.Projectiles.Remove(projectile);
        if (cleanup.Projectiles.Count == 0)
            RemComp<ProjectileReferenceCleanupComponent>(target.Value);
    }

    /// <summary>
    /// Changes the weapon reference while retaining whether this projectile was fired.
    /// </summary>
    public void SetWeapon(Entity<ProjectileComponent?> projectile, EntityUid? weapon)
    {
        if (!Resolve(projectile, ref projectile.Comp, logMissing: false))
            return;

        var uid = projectile.Owner;
        var comp = projectile.Comp;
        if (TerminatingOrDeleted(uid) || comp.Deleted)
            return;

        var old = comp.Weapon;
        comp.WasShot |= weapon != null;
        comp.Weapon = TerminatingOrDeleted(weapon) ? null : weapon;
        UnlinkReference(uid, comp, old);
        LinkReference(uid, comp.Weapon);
        Dirty(uid, comp);
    }

    /// <summary>
    /// Sets the original shooter used by predicted projectile interactions.
    /// </summary>
    public void SetOriginalShooter(Entity<ProjectileComponent?> projectile, EntityUid? shooter)
    {
        if (!Resolve(projectile, ref projectile.Comp, logMissing: false))
            return;

        var uid = projectile.Owner;
        var comp = projectile.Comp;
        if (TerminatingOrDeleted(uid) || comp.Deleted)
            return;

        var old = comp.OriginalShooter;
        comp.OriginalShooter = TerminatingOrDeleted(shooter) ? null : shooter;
        UnlinkReference(uid, comp, old);
        LinkReference(uid, comp.OriginalShooter);
        Dirty(uid, comp);
    }

    /// <summary>
    /// Ignores a live target until the projectile is reflected, teleported or reset.
    /// </summary>
    public void AddIgnoredEntity(Entity<ProjectileComponent?> projectile, EntityUid target)
    {
        if (!Resolve(projectile, ref projectile.Comp, logMissing: false))
            return;

        var uid = projectile.Owner;
        var comp = projectile.Comp;
        if (TerminatingOrDeleted(uid) || comp.Deleted || TerminatingOrDeleted(target) || comp.IgnoredEntities.Contains(target))
            return;

        comp.IgnoredEntities.Add(target);
        LinkReference(uid, target);
        Dirty(uid, comp);
    }

    /// <summary>
    /// Clears ignored targets and their reverse links.
    /// </summary>
    public void ClearIgnoredEntities(Entity<ProjectileComponent?> projectile, bool dirty = true)
    {
        if (!Resolve(projectile, ref projectile.Comp, logMissing: false))
            return;

        var uid = projectile.Owner;
        var comp = projectile.Comp;
        var targets = comp.IgnoredEntities.ToArray();
        comp.IgnoredEntities.Clear();
        foreach (var target in targets)
            UnlinkReference(uid, comp, target);
        if (dirty && !TerminatingOrDeleted(uid) && !comp.Deleted)
            Dirty(uid, comp);
    }

    private void ResetReferences(EntityUid uid, ProjectileComponent comp, bool dirty = true)
    {
        var shooter = comp.Shooter;
        var weapon = comp.Weapon;
        var originalShooter = comp.OriginalShooter;
        comp.Shooter = null;
        comp.Weapon = null;
        comp.OriginalShooter = null;
        comp.WasShot = false;
        ClearIgnoredEntities((uid, comp), dirty);
        UnlinkReference(uid, comp, shooter);
        UnlinkReference(uid, comp, weapon);
        UnlinkReference(uid, comp, originalShooter);
    }
    // Arcane-End
}
