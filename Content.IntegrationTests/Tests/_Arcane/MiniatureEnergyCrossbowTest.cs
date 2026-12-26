using System.Linq;
using Content.Client.Weapons.Ranged.Components;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Projectiles;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Ranged.Components;
using Content.Trauma.Shared.Projectiles;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class MiniatureEnergyCrossbowTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task CrossbowRegeneratesOneBoltAndOnlyKnocksDownCrawlers()
    {
        await AddAtmosphere();
        await AddGravity();
        var target = await SpawnTarget("MobHuman");
        var crossbow = await PlaceInHands("WeaponEnergyCrossbow");
        await SetCombatMode(true);
        await Pair.RunSeconds(1.1f);

        await Client.WaitAssertion(() =>
            Assert.That(CEntMan.HasComponent<AmmoCounterComponent>(ToClient(crossbow)), Is.True));

        await Server.WaitAssertion(() =>
        {
            var crawler = ToServer(target);
            var held = SEntMan.SpawnEntity("Pen", SEntMan.GetCoordinates(TargetCoords));
            Assert.That(HandSys.TryPickup(crawler, held), Is.True);

            ShootAt(crawler);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(crawler), Is.True);
            Assert.That(HandSys.GetActiveItem(crawler), Is.Null);
        });

        await Pair.RunSeconds(0.5f);
        await Server.WaitAssertion(() =>
            Assert.That(SGun.GetAmmoCount(ToServer(crossbow)), Is.Zero));

        await Pair.RunSeconds(0.6f);
        await Server.WaitAssertion(() =>
        {
            var nonCrawler = SEntMan.SpawnEntity("MobHuman", SEntMan.GetCoordinates(TargetCoords));
            SEntMan.RemoveComponent<CrawlerComponent>(nonCrawler);
            ShootAt(nonCrawler);
            Assert.That(SEntMan.HasComponent<KnockedDownComponent>(nonCrawler), Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(nonCrawler), Is.False);
        });

        void ShootAt(EntityUid victim)
        {
            var gunUid = ToServer(crossbow);
            Assert.That(SGun.GetAmmoCapacity(gunUid), Is.EqualTo(1));
            Assert.That(SGun.GetAmmoCount(gunUid), Is.EqualTo(1));
            Assert.That(SGun.AttemptShoot(SPlayer,
                (gunUid, SEntMan.GetComponent<GunComponent>(gunUid)), SEntMan.GetCoordinates(TargetCoords)), Is.True);
            Assert.That(SGun.GetAmmoCount(gunUid), Is.Zero);

            var projectile = SEntMan.EntityQuery<ProjectileComponent>().Single();
            SEntMan.System<PredictedProjectileSystem>().DoHit(projectile.Owner, victim);
        }
    }
}
