using System.Numerics;
using Content.Shared._Arcane.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._Arcane.Weapons.Ranged.Systems;

public sealed partial class ConvergingAmmoProviderSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ConvergingAmmoProviderComponent, GetAmmoCountEvent>(OnGetAmmoCount);
        SubscribeLocalEvent<ConvergingAmmoProviderComponent, TakeAmmoEvent>(OnTakeAmmo);
        SubscribeLocalEvent<ConvergingAmmoProviderComponent, GunShotEvent>(OnGunShot);
    }

    private void OnGetAmmoCount(EntityUid uid, ConvergingAmmoProviderComponent comp, ref GetAmmoCountEvent args)
    {
        args.Count = 1;
        args.Capacity = 1;
    }

    private void OnTakeAmmo(EntityUid uid, ConvergingAmmoProviderComponent comp, TakeAmmoEvent args)
    {
        if (comp.ChargeProjectiles.Count == 0 || comp.FullChargeProjectiles.Count == 0)
            return;

        UpdateCharge(uid, comp);

        if (comp.Charge < comp.MaxChargeTime)
        {
            foreach (var proto in comp.ChargeProjectiles)
            {
                var ent = PredictedSpawnAtPosition(proto, args.Coordinates);
                if (TryComp<AmmoComponent>(ent, out var ammo))
                    args.Ammo.Add((ent, ammo));
            }
        }
        else
        {
            var proto = comp.FullChargeProjectiles[comp.FullChargeIndex % comp.FullChargeProjectiles.Count];
            comp.FullChargeIndex = (comp.FullChargeIndex + 1) % comp.FullChargeProjectiles.Count;
            Dirty(uid, comp);

            var ent = PredictedSpawnAtPosition(proto, args.Coordinates);
            if (TryComp<AmmoComponent>(ent, out var ammo))
                args.Ammo.Add((ent, ammo));
        }
    }

    private void OnGunShot(EntityUid uid, ConvergingAmmoProviderComponent comp, ref GunShotEvent args)
    {
        var count = args.Ammo.Count;
        if (count <= 1)
            return;

        var t = comp.MaxChargeTime > 0f ? Math.Clamp(comp.Charge / comp.MaxChargeTime, 0f, 1f) : 1f;
        var spread = comp.MaxSpreadDegrees * (1f - t) * (1f - t);

        for (var i = 0; i < count; i++)
        {
            var ent = args.Ammo[i].Uid;
            if (ent == null || !TryComp<PhysicsComponent>(ent.Value, out var physics))
                continue;

            var vel = physics.LinearVelocity;
            if (vel.LengthSquared() < 0.001f)
                continue;

            var factor = (i / (float) (count - 1)) * 2f - 1f;
            var rotatedVel = RotateVector(vel, factor * spread);

            _physics.SetLinearVelocity(ent.Value, rotatedVel, body: physics);
            _transform.SetWorldRotation(ent.Value, rotatedVel.ToWorldAngle());
        }
    }

    private void UpdateCharge(EntityUid uid, ConvergingAmmoProviderComponent comp)
    {
        var now = _timing.CurTime;

        if (comp.LastShotTime != TimeSpan.Zero)
        {
            var elapsed = (float) (now - comp.LastShotTime).TotalSeconds;
            if (elapsed <= comp.DecayDelay)
            {
                comp.Charge = MathF.Min(comp.MaxChargeTime, comp.Charge + elapsed);
            }
            else
            {
                var decayTime = elapsed - comp.DecayDelay;
                comp.Charge = MathF.Max(0f, comp.Charge - decayTime * comp.DecayRate);
            }
        }

        comp.LastShotTime = now;
        Dirty(uid, comp);
    }

    private static Vector2 RotateVector(Vector2 v, float degrees)
    {
        var rad = degrees * MathF.PI / 180f;
        var cos = MathF.Cos(rad);
        var sin = MathF.Sin(rad);
        return new Vector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}
