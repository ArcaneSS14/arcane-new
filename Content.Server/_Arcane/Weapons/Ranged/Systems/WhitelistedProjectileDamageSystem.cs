using Content.Shared._Arcane.Weapons.Ranged.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Whitelist;
using Robust.Shared.Physics.Events;

namespace Content.Server._Arcane.Weapons.Ranged.Systems;

public sealed partial class WhitelistedProjectileDamageSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private DamageableSystem _damageable = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<WhitelistedProjectileDamageComponent, StartCollideEvent>(OnStartCollide);
    }

    private void OnStartCollide(EntityUid uid, WhitelistedProjectileDamageComponent comp, ref StartCollideEvent args)
    {
        if (!TryComp<ProjectileComponent>(uid, out var projectile))
            return;

        var target = args.OtherEntity;
        if (target == projectile.Shooter)
            return;

        if (comp.Whitelist != null && _whitelist.IsWhitelistPass(comp.Whitelist, target))
        {
            if (comp.HitEntities.Add(target))
            {
                _damageable.TryChangeDamage(target, comp.Damage, origin: projectile.Shooter);
            }

            if (!comp.PierceWhitelisted)
                QueueDel(uid);

            return;
        }

        if (comp.DeleteOnNonWhitelisted && args.OtherFixture.Hard)
            QueueDel(uid);
    }
}
