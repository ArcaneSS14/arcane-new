using Content.Shared.Damage.Components;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Server.Weapons.Ranged.Systems;

public sealed partial class GunSystem
{
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        /*
         * On server because client doesn't want to predict other's guns.
         */

        // Automatic firing without stopping if the AutoShootGunComponent component is exist and enabled
        var query = EntityQueryEnumerator<GunComponent>();

        while (query.MoveNext(out var uid, out var gun))
        {
            if (gun.NextFire > Timing.CurTime)
                continue;

            if (TryComp(uid, out AutoShootGunComponent? autoShoot))
            {
                if (!autoShoot.Enabled)
                    continue;

                AttemptShoot((uid, gun));
            }
            else if (gun.BurstActivated)
            {
                var parent = TransformSystem.GetParentUid(uid);
                // Arcane-Edit-Start: Never invent a direction for an interrupted burst.
                if (gun.ShootCoordinates == null)
                {
                    gun.BurstActivated = false;
                    gun.BurstShotsCount = 0;
                    gun.ShotCounter = 0;
                    gun.Target = null;
                    var entity = new Entity<GunComponent>(uid, gun);
                    DirtyField(entity.AsNullable(), nameof(GunComponent.BurstActivated));
                    DirtyField(entity.AsNullable(), nameof(GunComponent.BurstShotsCount));
                    DirtyField(entity.AsNullable(), nameof(GunComponent.ShotCounter));
                    continue;
                }
                // Arcane-Edit-End
                // Arcane-Edit-Start: Preserve the predicted shooter for a held gun even if the holder has no Damageable
                if (HasComp<DamageableComponent>(parent)
                    || (TryGetGun(parent, out var heldGun) && heldGun.Owner == uid))
                // Arcane-Edit-End
                    AttemptShoot(parent, (uid, gun)); // Arcane-Edit: trigger helper resets ShotCounter > continue the same burst
                else
                    AttemptShoot(uid, (uid, gun)); // Arcane-Edit: trigger helper resets ShotCounter > continue the same burst
            }
        }
    }
}
