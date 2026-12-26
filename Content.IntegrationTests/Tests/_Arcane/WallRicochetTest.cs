using System.Numerics;
using Content.Arcane.Shared.Weapons.Ranged.Ricochet;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Systems;
using Content.Shared.Projectiles;
using Robust.Shared.Physics.Components;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class WallRicochetTest : InteractionTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          parent: BaseBullet
          id: TestArcaneWallRicochetBolt
          components:
          - type: ArcaneWallRicochet
            remainingBounces: 2
          - type: Fixtures
            fixtures:
              projectile:
                shape: !type:PhysShapeCircle
                  radius: 0.15
                hard: false
                mask:
                - Impassable
                - BulletImpassable
              bounce:
                shape: !type:PhysShapeCircle
                  radius: 0.15
                hard: true
                mask:
                - Impassable
                - BulletImpassable
                restitution: 1
                friction: 0
              fly-by:
                shape: !type:PhysShapeCircle
                  radius: 1.5
                layer:
                - Impassable
                - MidImpassable
                - HighImpassable
                - LowImpassable
                hard: false
          - type: Projectile
            penetrationThreshold: 0
            damage:
              types:
                Heat: 30
        """;

    [TestCase(8f)]
    [TestCase(30f)]
    public async Task TwoWallBouncesThenNormalImpact(float speed)
    {
        var playerPosition = SEntMan.GetCoordinates(PlayerCoords);
        var start = playerPosition.Offset(new Vector2(0, 2));
        await SetTile(Plating, SEntMan.GetNetCoordinates(playerPosition.Offset(Vector2.UnitY)), MapData.Grid);
        for (var x = -3; x <= 3; x++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(start.Offset(new Vector2(x, 0))), MapData.Grid);

        EntityUid bolt = default;
        EntityUid leftWall = default;
        EntityUid rightWall = default;
        await Server.WaitAssertion(() =>
        {
            leftWall = SEntMan.SpawnAttachedTo("WallSolid", start.Offset(new Vector2(-3, 0)));
            rightWall = SEntMan.SpawnAttachedTo("WallSolid", start.Offset(new Vector2(3, 0)));
            bolt = SEntMan.SpawnAttachedTo("TestArcaneWallRicochetBolt", start);
            SGun.ShootProjectile(bolt, Vector2.UnitX, Vector2.Zero, null, speed: speed);
        });

        await WaitForBounce(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ArcaneWallRicochetComponent>(bolt).RemainingBounces, Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(bolt).LinearVelocity.X, Is.LessThan(0f));
            Assert.That(SEntMan.GetComponent<ProjectileComponent>(bolt).ProjectileSpent, Is.False);
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.GetTotalDamage(leftWall).Float(), Is.Zero);
            Assert.That(damage.GetTotalDamage(rightWall).Float(), Is.Zero);
        });

        await WaitForBounce(0);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<ArcaneWallRicochetComponent>(bolt).RemainingBounces, Is.Zero);
            Assert.That(SEntMan.GetComponent<PhysicsComponent>(bolt).LinearVelocity.X, Is.GreaterThan(0f));
            Assert.That(SEntMan.GetComponent<ProjectileComponent>(bolt).ProjectileSpent, Is.False);
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(damage.GetTotalDamage(leftWall).Float(), Is.Zero);
            Assert.That(damage.GetTotalDamage(rightWall).Float(), Is.Zero);
        });

        // Before the ten-second lifetime expires, the third contact must
        // actually damage the right wall and consume the projectile.
        await RunSeconds(1f);
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>();
            Assert.That(SEntMan.Deleted(bolt), Is.True);
            Assert.That(damage.GetTotalDamage(leftWall).Float(), Is.Zero);
            Assert.That(damage.GetTotalDamage(rightWall).Float(), Is.GreaterThan(0f));
        });

        // Use the exact same fixture geometry and test both a baseline velocity
        // and Hoshi's game velocity. Observe each bounce on a physics tick rather
        // than assuming identical contact timing at both velocities.
        async Task WaitForBounce(int remaining)
        {
            for (var i = 0; i < Pair.SecondsToTicks(1); i++)
            {
                await RunTicks(1);
                var current = -1;
                await Server.WaitAssertion(() =>
                {
                    Assert.That(SEntMan.TryGetComponent<ArcaneWallRicochetComponent>(bolt, out var ricochet), Is.True,
                        $"Projectile disappeared before reaching {remaining} remaining ricochets at speed {speed}.");
                    current = ricochet!.RemainingBounces;
                    Assert.That(current, Is.GreaterThanOrEqualTo(remaining), "Skipped a wall bounce between physics ticks.");
                });

                if (current == remaining)
                    return;
            }

            Assert.Fail($"No wall bounce reached {remaining} remaining ricochets at speed {speed} within one second.");
        }
    }
}
