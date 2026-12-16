// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Projectiles;
using Content.Trauma.Shared.Projectiles;
using Robust.Client.Physics;

namespace Content.Trauma.Client.Projectiles;

/// <summary>
/// Keeps server projectiles interpolated instead of predicting their trajectory on the client. <!-- Arcane-Edit: predicted hiding > server interpolation -->
/// </summary>
public sealed partial class PredictedProjectileSystem : EntitySystem
{
    [Dependency] private PhysicsSystem _physics = default!;

    [SubscribeLocalEvent]
    private void OnUpdateIsPredicted(Entity<ProjectileComponent> ent, ref UpdateIsPredictedEvent args)
    {
        args.IsPredicted = false; // Arcane-Edit: predicted trajectory > server interpolation
    }

    [SubscribeNetworkEvent]
    private void OnShotPredictedProjectile(ShotPredictedProjectileEvent args)
    {
        var uid = GetEntity(args.Projectile);
        if (!uid.IsValid())
            return;

        _physics.UpdateIsPredicted(uid);
        // Arcane-Edit-Start
        // Keep interpolation when the shooter's projectile notification arrives.
        // Arcane-Edit-End
    }
}
