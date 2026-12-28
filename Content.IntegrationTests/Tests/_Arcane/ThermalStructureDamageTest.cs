using Content.IntegrationTests.Fixtures;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ThermalStructureDamageTest : GameTest
{
    [Test]
    public async Task OrdinaryClosetsAndPulseModesKeepMaterialResistance()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>();
            var closet = SEntMan.SpawnEntity("ClosetTool", map.GridCoords);
            var locker = SEntMan.SpawnEntity("LockerSecurity", map.GridCoords);
            var wall = SEntMan.SpawnEntity("WallSolid", map.GridCoords);

            // The old closet shielded 10 Heat, including low-damage laser hits.
            damage.TryChangeDamage(closet, new DamageSpecifier { DamageDict = { ["Heat"] = 7 } });
            Assert.That(damage.GetTotalDamage(closet), Is.EqualTo(FixedPoint2.Zero));
            damage.TryChangeDamage(closet, new DamageSpecifier { DamageDict = { ["Heat"] = 15 } });
            Assert.That(damage.GetTotalDamage(closet), Is.EqualTo(FixedPoint2.New(6)));

            // The existing locker and steel wall keep their material behavior.
            damage.TryChangeDamage(locker, new DamageSpecifier { DamageDict = { ["Heat"] = 15 } });
            Assert.That(damage.GetTotalDamage(locker), Is.EqualTo(FixedPoint2.New(6)));
            damage.TryChangeDamage(wall, new DamageSpecifier { DamageDict = { ["Heat"] = 15 } });
            Assert.That(damage.GetTotalDamage(wall), Is.EqualTo(FixedPoint2.New(5)));

            var light = ProjectileDamage("PulseGunBulletLight");
            var normal = ProjectileDamage("PulseGunBullet");
            var heavy = ProjectileDamage("PulseGunBulletHeavy");
            Assert.That(light.DamageDict["Heat"], Is.EqualTo(FixedPoint2.New(20)));
            Assert.That(light.DamageDict["Blunt"], Is.EqualTo(FixedPoint2.New(5)));
            Assert.That(light.DamageDict.ContainsKey("Structural"), Is.False);
            Assert.That(normal.DamageDict["Heat"], Is.EqualTo(FixedPoint2.New(30)));
            Assert.That(normal.DamageDict["Blunt"], Is.EqualTo(FixedPoint2.New(5)));
            Assert.That(normal.DamageDict.ContainsKey("Structural"), Is.False);
            Assert.That(heavy.DamageDict["Structural"], Is.EqualTo(FixedPoint2.New(80)));

            damage.TryChangeDamage(wall, light);
            Assert.That(damage.GetTotalDamage(wall), Is.EqualTo(FixedPoint2.New(15)));
            damage.TryChangeDamage(wall, normal);
            Assert.That(damage.GetTotalDamage(wall), Is.EqualTo(FixedPoint2.New(35)));

            // Structural damage retains the pre-overhaul resistance.
            var structural = new DamageSpecifier { DamageDict = { ["Structural"] = 20 } };
            damage.TryChangeDamage(wall, structural);
            Assert.That(damage.GetTotalDamage(wall), Is.EqualTo(FixedPoint2.New(52)));
            AssertStructural("WallSolidDiagonal", FixedPoint2.New(20));
            AssertStructural("WallReinforced", FixedPoint2.New(14));
            AssertStructural("WallReinforcedDiagonal", FixedPoint2.New(14));
            AssertStructural("WallShuttle", FixedPoint2.New(14));
            AssertStructural("WallShuttleDiagonal", FixedPoint2.New(14));
            AssertStructural("ClosetTool", FixedPoint2.New(10));

            // The new material protection is otherwise unchanged.
            var diagonal = SEntMan.SpawnEntity("WallSolidDiagonal", map.GridCoords);
            damage.TryChangeDamage(diagonal, new DamageSpecifier { DamageDict = { ["Heat"] = 15 } });
            Assert.That(damage.GetTotalDamage(diagonal), Is.EqualTo(FixedPoint2.New(5)));
            damage.TryChangeDamage(diagonal, new DamageSpecifier { DamageDict = { ["Ballistic"] = 20 } });
            Assert.That(damage.GetTotalDamage(diagonal), Is.EqualTo(FixedPoint2.New(12)));

            // Airlock assemblies still use the unmodified common steel modifier.
            AssertStructural("AirlockAssembly", FixedPoint2.New(17));
            AssertStructural("BlastDoorFrame", FixedPoint2.New(14));

            void AssertStructural(string prototype, FixedPoint2 expected)
            {
                var target = SEntMan.SpawnEntity(prototype, map.GridCoords);
                damage.TryChangeDamage(target, structural);
                Assert.That(damage.GetTotalDamage(target), Is.EqualTo(expected), prototype);
            }

            DamageSpecifier ProjectileDamage(string prototype)
                => SEntMan.GetComponent<ProjectileComponent>(
                    SEntMan.SpawnEntity(prototype, map.GridCoords)).Damage;
        });
    }
}
