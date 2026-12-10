using System.Linq;
using Content.IntegrationTests.Tests.Helpers;
using Content.Shared.Anomaly;
using Content.Shared.Anomaly.Components;
using Content.Shared.Projectiles;
using Content.Shared.Trigger;
using Content.Shared.Trigger.Components;
using Content.Shared.Trigger.Systems;
using Content.Trauma.Shared.Projectiles;
using Content.Trauma.Shared.Viewcone;
using Content.Trauma.Shared.Viewcone.Components;
using Robust.Shared.Containers;
using Content.Trauma.Common.CCVar;
using Robust.Shared.Spawners;

namespace Content.IntegrationTests.Tests._Arcane;

/// <summary>References must be cleared before their targets disappear from network state.</summary>
[EnsureCVar(Side.Server, typeof(TraumaCVars), nameof(TraumaCVars.DisableVisionEffects), false)]
public sealed class RuntimeReferenceTest : GameTest
{
    private sealed class TimerListenerSystem : TestListenerSystem<TriggerEvent>;

    private sealed class HitInterruptionSystem : TestListenerSystem<ProjectileHitEvent>
    {
        public EntityUid? Projectile;
        public bool RemoveComponent;

        protected override void OnDirectedEvent(Entity<TestListenerComponent> ent, ref ProjectileHitEvent args)
        {
            base.OnDirectedEvent(ent, ref args);
            if (Projectile != ent.Owner)
                return;
            Projectile = null;
            if (RemoveComponent)
                RemComp<ProjectileComponent>(ent);
            else
                EntityManager.DeleteEntity(ent);
        }
    }

    private sealed class ReflectInterruptionSystem : TestListenerSystem<ProjectileReflectAttemptEvent>
    {
        public EntityUid? Reflector;

        protected override void OnDirectedEvent(Entity<TestListenerComponent> ent, ref ProjectileReflectAttemptEvent args)
        {
            base.OnDirectedEvent(ent, ref args);
            if (Reflector != ent.Owner)
                return;
            Reflector = null;
            args.Cancelled = true;
            EntityManager.DeleteEntity(args.ProjUid);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task ProjectileRemovedDuringHitCannotRecreateReferenceLinks(bool removeComponent)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var target = SSpawnAtPosition("MobHuman", map.GridCoords);
            var weapon = SSpawnAtPosition(null, map.GridCoords);
            var uid = SSpawnAtPosition("TestReferenceProjectile", map.GridCoords);
            var comp = SComp<ProjectileComponent>(uid);
            comp.Penetrate = true;
            var projectiles = Server.System<SharedProjectileSystem>();
            projectiles.SetWeapon(uid, comp, weapon);
            SEntMan.EnsureComponent<TestListenerComponent>(uid);
            var listener = Server.System<HitInterruptionSystem>();
            listener.Projectile = uid;
            listener.RemoveComponent = removeComponent;
            Server.System<PredictedProjectileSystem>().DoHit(uid, target);
            Assert.That(listener.Projectile, Is.Null);
            Assert.That(SHasComp<ProjectileComponent>(uid), Is.False);
            Assert.That(SHasComp<ProjectileReferenceCleanupComponent>(weapon), Is.False);
            // Event callers may retain the old component after removal.
            projectiles.SetShooter(uid, comp, target);
            projectiles.SetWeapon(uid, comp, target);
            projectiles.SetOriginalShooter(uid, comp, target);
            projectiles.AddIgnoredEntity(uid, comp, target);
            Assert.That(SHasComp<ProjectileReferenceCleanupComponent>(target), Is.False);
            Assert.That(comp.IgnoredEntities, Is.Empty);
        });
    }

    [Test]
    public async Task ProjectileDeletedDuringReflectionCannotRecreateReferenceLinks()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var target = SSpawnAtPosition("MobHuman", map.GridCoords);
            var uid = SSpawnAtPosition("TestReferenceProjectile", map.GridCoords);
            var comp = SComp<ProjectileComponent>(uid);
            Server.System<SharedProjectileSystem>().SetWeapon(uid, comp, target);
            SEntMan.EnsureComponent<TestListenerComponent>(target);
            var listener = Server.System<ReflectInterruptionSystem>();
            listener.Reflector = target;
            Server.System<PredictedProjectileSystem>().DoHit(uid, target);
            Assert.That(listener.Reflector, Is.Null);
            Assert.That(SEntMan.EntityExists(uid), Is.False);
            Assert.That(SHasComp<ProjectileReferenceCleanupComponent>(target), Is.False);
        });
    }

    [Test]
    public async Task DeletedReferencesAreClearedInClientStateWhileLiveReferencesRemain()
    {
        var map = await Pair.CreateTestMap();
        var previous = ServerSession!.AttachedEntity;
        EntityUid source = default, projectile = default, timerUid = default, effect = default, survivor = default;
        NetEntity projectileNet = default, timerNet = default, effectNet = default, survivorNet = default;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var viewer = SSpawnAtPosition("MobHuman", map.GridCoords);
                Server.PlayerMan.SetAttachedEntity(ServerSession, viewer);
                source = SSpawnAtPosition(null, map.GridCoords);
                survivor = SSpawnAtPosition(null, map.GridCoords);
                survivorNet = SEntMan.GetNetEntity(survivor);
                projectile = SSpawnAtPosition(null, map.GridCoords);
                var comp = SEntMan.EnsureComponent<ProjectileComponent>(projectile);
                var projectiles = Server.System<SharedProjectileSystem>();
                projectiles.SetShooter(projectile, comp, source);
                projectiles.SetWeapon(projectile, comp, source);
                projectiles.SetOriginalShooter(projectile, comp, source);
                projectiles.AddIgnoredEntity(projectile, comp, source);
                projectiles.AddIgnoredEntity(projectile, comp, survivor);
                timerUid = SSpawnAtPosition(null, map.GridCoords);
                var timer = SEntMan.EnsureComponent<TimerTriggerComponent>(timerUid);
                timer.Delay = TimeSpan.FromMinutes(1);
                timer.Popup = null;
                Server.System<TriggerSystem>().ActivateTimerTrigger((timerUid, timer), source);
                Server.System<ViewconeEffectSystem>().SpawnEffect(source, ViewconeEffectSystem.TalkEffect);
                effect = SComp<ViewconeEffectSourceComponent>(source).ActiveEffects.Single();
                SComp<TimedDespawnComponent>(effect).Lifetime = 60;
                projectileNet = SEntMan.GetNetEntity(projectile);
                timerNet = SEntMan.GetNetEntity(timerUid);
                effectNet = SEntMan.GetNetEntity(effect);
            });
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                Assert.That(CComp<ProjectileComponent>(CEntMan.GetEntity(projectileNet)).Shooter, Is.Not.Null);
                Assert.That(CComp<TimerTriggerComponent>(CEntMan.GetEntity(timerNet)).User, Is.Not.Null);
                Assert.That(CComp<ViewconeOccludableComponent>(CEntMan.GetEntity(effectNet)).Source, Is.Not.Null);
            });
            await Server.WaitPost(() => SEntMan.DeleteEntity(source));
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var comp = CComp<ProjectileComponent>(CEntMan.GetEntity(projectileNet));
                Assert.That(comp.Shooter, Is.Null);
                Assert.That(comp.Weapon, Is.Null);
                Assert.That(comp.OriginalShooter, Is.Null);
                Assert.That(comp.IgnoredEntities, Is.EqualTo(new[] { CEntMan.GetEntity(survivorNet) }));
                Assert.That(comp.WasShot, Is.True);
                Assert.That(CComp<TimerTriggerComponent>(CEntMan.GetEntity(timerNet)).User, Is.Null);
                Assert.That(CComp<ViewconeOccludableComponent>(CEntMan.GetEntity(effectNet)).Source, Is.Null);
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession, previous));
        }
    }

    [TestPrototypes]
    private const string Prototypes = """
- type: entity
  id: TestReferenceProjectile
  parent: BulletLightRifle
  components:
  - type: Projectile
    damage:
      types:
        Blunt: 1
    onlyCollideWhenShot: true
    deleteOnCollide: false
    penetrationThreshold: 0

- type: entity
  id: TestExpiringCore
  components:
  - type: AnomalyCore
    timeToDecay: -1
    decayPrototype: TestInertCore
    hazardousAnomalyPrototype: AnomalyPyroclastic

- type: entity
  id: TestInertCore
  components:
  - type: AnomalyCore
    isDecayed: true

- type: entity
  id: TestFreshCore
  parent: TestExpiringCore
  components:
  - type: AnomalyCore
    timeToDecay: 600
""";

    [Test]
    public async Task ProjectileReferencesExpireWithoutDisarmingFiredProjectiles()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var source = SSpawnAtPosition(null, map.GridCoords);
            var survivor = SSpawnAtPosition(null, map.GridCoords);
            var uid = SSpawnAtPosition("TestReferenceProjectile", map.GridCoords);
            var comp = SComp<ProjectileComponent>(uid);
            var projectiles = Server.System<SharedProjectileSystem>();
            projectiles.SetWeapon(uid, comp, source);
            projectiles.SetShooter(uid, comp, source);
            projectiles.SetOriginalShooter(uid, comp, source);
            projectiles.AddIgnoredEntity(uid, comp, source);
            projectiles.AddIgnoredEntity(uid, comp, survivor);
            Assert.That(SComp<ProjectileReferenceCleanupComponent>(source).Projectiles, Does.Contain(uid));

            SEntMan.DeleteEntity(source);
            Assert.That(comp.Shooter, Is.Null);
            Assert.That(comp.Weapon, Is.Null);
            Assert.That(comp.OriginalShooter, Is.Null);
            Assert.That(comp.IgnoredEntities, Is.EqualTo(new[] { survivor }));
            Assert.That(comp.WasShot, Is.True);
            // A hit can destroy its target before penetration records the ignored entity.
            projectiles.AddIgnoredEntity(uid, comp, source);
            Assert.That(comp.IgnoredEntities, Does.Not.Contain(source));

            var target = SSpawnAtPosition("MobHuman", map.GridCoords);
            var hits = Server.System<PredictedProjectileSystem>();
            hits.DoHit(uid, target);
            Assert.That(comp.ProjectileSpent, Is.True, "Deleting a gun must not disarm its shot.");
            var unfired = SSpawnAtPosition("TestReferenceProjectile", map.GridCoords);
            hits.DoHit(unfired, target);
            Assert.That(SComp<ProjectileComponent>(unfired).ProjectileSpent, Is.False);

            projectiles.ClearIgnoredEntities(uid, comp);
            Assert.That(SHasComp<ProjectileReferenceCleanupComponent>(survivor), Is.False);
            projectiles.AddIgnoredEntity(uid, comp, survivor);
            SEntMan.DeleteEntity(uid);
            Assert.That(SHasComp<ProjectileReferenceCleanupComponent>(survivor), Is.False);
        });
    }

    [Test]
    public async Task TimerReleasesActivatorOnDeletionCompletionAndCancellation()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition(null, map.GridCoords);
            var uid = SSpawnAtPosition(null, map.GridCoords);
            var timer = SEntMan.EnsureComponent<TimerTriggerComponent>(uid);
            timer.Popup = null;
            SEntMan.EnsureComponent<TestListenerComponent>(uid);
            var triggers = Server.System<TriggerSystem>();
            var listener = Server.System<TimerListenerSystem>();
            Assert.That(triggers.ActivateTimerTrigger((uid, timer), user), Is.True);
            Assert.That(timer.User, Is.EqualTo(user));
            SEntMan.DeleteEntity(user);
            Assert.That(timer.User, Is.Null);
            timer.NextTrigger = SGameTiming.CurTime;
            triggers.Update(0);
            Assert.That(SHasComp<ActiveTimerTriggerComponent>(uid), Is.False);
            Assert.That(listener.GetEvents(uid).Single(e => e.Key == "timer").User, Is.Null);

            user = SSpawnAtPosition(null, map.GridCoords);
            listener.Clear(uid);
            Assert.That(triggers.ActivateTimerTrigger((uid, timer), user), Is.True);
            timer.NextTrigger = SGameTiming.CurTime;
            triggers.Update(0);
            Assert.That(listener.GetEvents(uid).Single(e => e.Key == "timer").User, Is.EqualTo(user));
            Assert.That(timer.User, Is.Null);
            Assert.That(SHasComp<TimerTriggerUserCleanupComponent>(user), Is.False);

            Assert.That(triggers.ActivateTimerTrigger((uid, timer), user), Is.True);
            Assert.That(triggers.StopTimerTrigger((uid, timer)), Is.True);
            Assert.That(timer.User, Is.Null);
            Assert.That(SHasComp<TimerTriggerUserCleanupComponent>(user), Is.False);
        });
    }

    [Test]
    public async Task ViewconeEffectsOutliveDeletedSourcesWithoutKeepingTheirUid()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var source = SSpawnAtPosition(null, map.GridCoords);
            var effects = Server.System<ViewconeEffectSystem>();
            effects.SpawnEffect(source, ViewconeEffectSystem.TalkEffect);
            var effect = SComp<ViewconeEffectSourceComponent>(source).ActiveEffects.Single();
            Assert.That(SComp<ViewconeOccludableComponent>(effect).Source, Is.EqualTo(source));
            SEntMan.DeleteEntity(source);
            Assert.That(SEntMan.EntityExists(effect), Is.True);
            Assert.That(SComp<ViewconeOccludableComponent>(effect).Source, Is.Null);

            var survivor = SSpawnAtPosition(null, map.GridCoords);
            effects.SpawnEffect(survivor, ViewconeEffectSystem.TalkEffect);
            var other = SComp<ViewconeEffectSourceComponent>(survivor).ActiveEffects.Single();
            SEntMan.DeleteEntity(other);
            Assert.That(SHasComp<ViewconeEffectSourceComponent>(survivor), Is.False);
        });
    }

    [Test]
    public async Task MultipleCoreReplacementsDoNotInvalidateTheExpiryQuery()
    {
        var map = await Pair.CreateTestMap();
        EntityUid first = default, second = default, fresh = default, holder = default;
        await Server.WaitAssertion(() =>
        {
            holder = SSpawnAtPosition(null, map.GridCoords);
            var containers = Server.System<SharedContainerSystem>();
            var slot = containers.EnsureContainer<ContainerSlot>(holder, "core");
            first = SSpawnAtPosition("TestExpiringCore", map.GridCoords);
            second = SSpawnAtPosition("TestExpiringCore", map.GridCoords);
            fresh = SSpawnAtPosition("TestFreshCore", map.GridCoords);
            Assert.That(containers.Insert(first, slot), Is.True);
            Server.System<SharedAnomalyCoreSystem>().Update(0);
            var replacement = slot.ContainedEntity!.Value;
            Assert.That(replacement, Is.Not.EqualTo(first));
            var inert = SComp<AnomalyCoreComponent>(replacement);
            Assert.That(inert.IsDecayed, Is.True);
            Assert.That(inert.ReactivationPrototype!.Value.Id, Is.EqualTo("TestExpiringCore"));
            Assert.That(inert.HazardousAnomalyPrototype!.Value.Id, Is.EqualTo("AnomalyPyroclastic"));
            Assert.That(SComp<AnomalyCoreComponent>(fresh).IsDecayed, Is.False);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(first), Is.False);
            Assert.That(SEntMan.EntityExists(second), Is.False);
            Assert.That(SEntMan.EntityExists(fresh), Is.True);
        });
    }
}
