using Content.Arcane.Common.Camera;
using Content.Shared.Camera;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Spawners;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{

    private static float GetChargeGunshotPitch((int Count, int Capacity)? chargeAmmo, int shotIndex)
    {
        if (chargeAmmo is not { } ammo || ammo.Count <= 0 || ammo.Capacity <= 1)
            return 1f;

        // Count includes the current shot: full charge has pitch 1, the last shot reaches the minimum.
        const float minimumPitch = 0.3f;
        var remaining = Math.Clamp((float) (ammo.Count - shotIndex - 1) / (ammo.Capacity - 1), 0f, 1f);
        var depleted = 1f - remaining;
        return 1f - (1f - minimumPitch) * depleted * depleted;
    }

    private void ExtendGunshotLifetime(EntityUid audio, float pitch)
    {
        if (!(pitch > 0f && pitch < 1f) || !TryComp<TimedDespawnComponent>(audio, out var despawn))
            return;

        // The engine starts with the unpitched duration plus a despawn buffer.
        var duration = despawn.Lifetime - SharedAudioSystem.AudioDespawnBuffer;
        despawn.Lifetime += Math.Max(0f, duration / pitch - duration);
    }

    private void DoArcaneGunScreenshake(EntityUid user, Entity<GunComponent> gun)
    {
        ArcaneScreenshakeRequest.Raise(EntityManager, user, null, new ArcaneScreenshakeParameters(0.085f * gun.Comp.CameraRecoilScalarModified, 1.2f, 0.008f));
    }
}
