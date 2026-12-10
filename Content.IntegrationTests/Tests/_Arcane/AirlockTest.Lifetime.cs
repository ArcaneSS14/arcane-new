using Content.Server.Doors.Systems;
using Content.Shared.Damage;
using Content.Shared.Doors.Components;
using Robust.Shared.Physics.Systems;
using Content.IntegrationTests.Tests.Helpers;
using Content.Shared.Damage.Systems;

namespace Content.IntegrationTests.Tests.Doors;

public sealed partial class AirlockTest
{
    private sealed class CrushInterruptionSystem : TestListenerSystem<DamageChangedEvent>
    {
        public EntityUid? Door;
        public bool RemoveComponent;

        protected override void OnDirectedEvent(Entity<TestListenerComponent> ent, ref DamageChangedEvent args)
        {
            base.OnDirectedEvent(ent, ref args);
            if (Door is not { } door)
                return;
            Door = null;
            if (RemoveComponent)
                RemComp<DoorComponent>(door);
            else
                EntityManager.DeleteEntity(door);
        }
    }

    [TestPrototypes]
    private const string CrushPrototypes = """
- type: entity
  id: TestCrushTarget
  parent: AirlockPhysicsDummy
  components:
  - type: Fixtures
    fixtures:
      fix1:
        shape: !type:PhysShapeCircle
          radius: 0.3
        layer: [Impassable]
        mask: [LowImpassable]

- type: entity
  id: TestCrushReactionTarget
  parent: TestCrushTarget
  components:
  - type: Damageable
  - type: Injurable
    damageContainer: Inorganic

- type: entity
  id: TestFragileCrushTarget
  parent: TestCrushTarget
  components:
  - type: Damageable
  - type: Injurable
    damageContainer: Inorganic
  - type: Destructible
    thresholds:
    - trigger: !type:DamageTrigger
        damage: 1
      behaviors:
      - !type:DoActsBehavior
        acts: [Destruction]
""";

    [TestCase(false)]
    [TestCase(true)]
    public async Task TechleadCrushStopsWhenItsDoorIsRemovedDuringDamage(bool removeComponent)
    {
        var map = await Pair.CreateTestMap();
        EntityUid uid = default, first = default, second = default;
        await Server.WaitAssertion(() =>
        {
            uid = SSpawnAtPosition("AirlockDummy", map.GridCoords);
            Server.System<SharedPhysicsSystem>().SetCanCollide(uid, false);
            first = SSpawnAtPosition("TestCrushReactionTarget", map.GridCoords);
            second = SSpawnAtPosition("TestCrushReactionTarget", map.GridCoords);
            SEntMan.EnsureComponent<TestListenerComponent>(first);
            SEntMan.EnsureComponent<TestListenerComponent>(second);
            SComp<DoorComponent>(uid).CrushDamage = new DamageSpecifier { DamageDict = { ["Blunt"] = 1 } };
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var listener = Server.System<CrushInterruptionSystem>();
            listener.Door = uid;
            listener.RemoveComponent = removeComponent;
            var comp = SComp<DoorComponent>(uid);
            var doors = Server.System<DoorSystem>();
            doors.Crush(uid);
            Assert.That(listener.Door, Is.Null, "A victim must have received crush damage.");
            Assert.That(SHasComp<DoorComponent>(uid), Is.False);
            Assert.That(SHasComp<DoorCrushedCleanupComponent>(first), Is.False);
            Assert.That(SHasComp<DoorCrushedCleanupComponent>(second), Is.False);
            Assert.That(comp.CurrentlyCrushing, Is.Empty);
            // Stale callers holding the removed component must also be harmless.
            doors.Crush(uid, comp);
        });
    }

    [Test]
    public async Task TechleadDoorDropsDeletedCrushTargetsAndClearsSurvivorsOnOpening()
    {
        var map = await Pair.CreateTestMap();
        EntityUid uid = default, first = default, second = default, fragile = default;
        await Server.WaitAssertion(() =>
        {
            uid = SSpawnAtPosition("AirlockDummy", map.GridCoords);
            // Query the overlap without letting the solver push victims away first.
            Server.System<SharedPhysicsSystem>().SetCanCollide(uid, false);
            first = SSpawnAtPosition("TestCrushTarget", map.GridCoords);
            second = SSpawnAtPosition("TestCrushTarget", map.GridCoords);
        });
        // Physics inserts new fixtures into the broadphase during a tick.
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var doors = Server.System<DoorSystem>();
            var comp = SComp<DoorComponent>(uid);
            Assert.That(doors.GetColliding(uid), Does.Contain(first));
            doors.Crush(uid);
            Assert.That(comp.CurrentlyCrushing, Does.Contain(first));
            Assert.That(comp.CurrentlyCrushing, Does.Contain(second));
            SEntMan.DeleteEntity(first);
            Assert.That(comp.CurrentlyCrushing, Is.EquivalentTo(new[] { second }));
            doors.OnPartialOpen(uid);
            Assert.That(comp.CurrentlyCrushing, Is.Empty);
            Assert.That(SHasComp<DoorCrushedCleanupComponent>(second), Is.False);

            fragile = SSpawnAtPosition("TestFragileCrushTarget", map.GridCoords);
            comp.CrushDamage = new DamageSpecifier { DamageDict = { ["Blunt"] = 100 } };
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => Server.System<DoorSystem>().Crush(uid));
        // Destructible queues deletion; reference cleanup runs when deletion is processed.
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var comp = SComp<DoorComponent>(uid);
            Assert.That(SEntMan.EntityExists(fragile), Is.False);
            Assert.That(comp.CurrentlyCrushing, Does.Not.Contain(fragile));
            Assert.That(comp.CurrentlyCrushing, Does.Contain(second));
            SEntMan.DeleteEntity(uid);
            Assert.That(SHasComp<DoorCrushedCleanupComponent>(second), Is.False);
        });
    }
}
