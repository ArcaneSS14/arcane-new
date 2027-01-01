using Content.Arcane.Shared.Augments;
using Content.Goobstation.Common.Stunnable;
using Content.Goobstation.Server.Emoting;
using Content.IntegrationTests.Fixtures;
using Content.Medical.Common.Body;
using Content.Medical.Shared.Body;
using Content.Server.Atmos.Components;
using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Trauma.Shared.Areas;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class EmoteSpamPunishmentTest : GameTest
{
    private static readonly ProtoId<TagPrototype> StunImmune = "StunImmune";
    private static readonly ProtoId<DamageTypePrototype> Shock = "Shock";
    private static readonly ProtoId<OrganCategoryPrototype> CnsSlot = "ArcaneCnsRebooter";

    [TestPrototypes]
    private const string BodyGibPrototype = """
        - type: entity
          parent: MobHuman
          id: TestEmotePunishmentBodyGib
          components:
          - type: Destructible
            thresholds:
            - trigger: !type:DamageTrigger
                damage: 50
              behaviors:
              - !type:GibBehavior
        """;

    [Test]
    public async Task SecurityAndHosPunishWithoutDamageEvenWithStunResistance()
    {
        var brig = await Pair.CreateTestMap();
        var hos = await Pair.CreateTestMap();
        EntityUid human = default, ipc = default, implant = default;

        await Server.WaitAssertion(() =>
        {
            human = SpawnInArea("MobHuman", "AreaBrigMed", brig);
            ipc = SpawnInArea("MobIPC", "AreaOfficeHos", hos);
            SEntMan.RemoveComponent<BarotraumaComponent>(human);
            SEntMan.EnsureComponent<BreathingImmunityComponent>(human);
            var tags = SEntMan.System<TagSystem>();
            tags.TryAddTag(human, StunImmune);
            Assert.That(tags.HasTag(human, StunImmune), Is.True);
            SEntMan.EnsureComponent<StamcritResistComponent>(human);
            implant = SSpawnAtPosition("CnsRebooterAugment", brig.GridCoords);
            var rebooter = SComp<CnsRebooterComponent>(implant);
            rebooter.RebootDelay = TimeSpan.FromSeconds(1);
            rebooter.ProtectionDuration = TimeSpan.FromSeconds(4);
            var parts = SEntMan.System<BodyPartSystem>();
            var head = parts.FindBodyPart(human, BodyPartType.Head)!.Value;
            Assert.That(parts.TryAddSlot(head.AsNullable(), CnsSlot), Is.True);
            Assert.That(parts.InsertOrgan(head.AsNullable(), implant), Is.True);
            Assert.That(SEntMan.HasComponent<CnsRebooterUserComponent>(human), Is.True);

            foreach (var target in new[] { human, ipc })
            {
                var oldDamage = SEntMan.System<DamageableSystem>().GetTotalDamage(target);
                Punish(target);
                Assert.That(SEntMan.System<DamageableSystem>().GetTotalDamage(target), Is.EqualTo(oldDamage));
                AssertForcedCrit(target);
            }
        });

        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            // The automatic CNS reboot would normally have completed by now.
            Assert.That(SEntMan.HasComponent<StunnedComponent>(human), Is.True);
            Assert.That(SComp<CnsRebooterComponent>(implant).ProtectedUntil, Is.Null);
            Punish(human);
            AssertForcedCrit(human);
        });

        await RunSeconds(8.15f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<StunnedComponent>(human), Is.False);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(ipc), Is.False);
            Assert.That(SComp<CnsRebooterComponent>(implant).ProtectedUntil, Is.Not.Null);
            Punish(human);
            AssertForcedCrit(human);
        });

        await RunSeconds(4.15f);
        await Server.WaitAssertion(() =>
        {
            // Expiration of already-active immunity must not clear the punitive stun.
            Assert.That(SComp<CnsRebooterComponent>(implant).ProtectedUntil, Is.Null);
            Assert.That(SEntMan.HasComponent<StunnedComponent>(human), Is.True);
        });

        await RunSeconds(4.15f);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<StunnedComponent>(human), Is.False));
    }

    [Test]
    public async Task OrdinaryAreaDamagesOnlyTheHeadAndDoesNotTriggerGibThresholds()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>();
            var parts = SEntMan.System<BodyPartSystem>();
            var thresholds = SEntMan.System<MobThresholdSystem>();
            var prototypes = Server.ResolveDependency<IPrototypeManager>();

            foreach (var prototype in new[] { "MobHuman", "MobIPC", "TestEmotePunishmentBodyGib" })
            {
                var target = SSpawnAtPosition(prototype, map.GridCoords);
                Assert.That(SEntMan.System<AreaSystem>().GetArea(target), Is.Null);
                var head = parts.FindBodyPart(target, BodyPartType.Head)!.Value.Owner;
                var torso = parts.FindBodyPart(target, BodyPartType.Torso)!.Value.Owner;
                var headBefore = damage.GetTotalDamage(head);
                var torsoBefore = damage.GetTotalDamage(torso);
                var expected = (FixedPoint2) 50;
                var vitalBefore = thresholds.CheckVitalDamage(target);
                var hasSoftCrit = thresholds.TryGetThresholdForState(target, MobState.SoftCrit, out var threshold);
                if (hasSoftCrit)
                    expected = FixedPoint2.Max(expected, threshold!.Value - vitalBefore);

                Assert.That(SComp<MobStateComponent>(target).CurrentState, Is.EqualTo(MobState.Alive));
                Punish(target);

                Assert.That(hasSoftCrit, Is.EqualTo(prototype != "MobIPC"));
                Assert.That(SComp<MobStateComponent>(target).CurrentState,
                    Is.EqualTo(hasSoftCrit ? MobState.SoftCrit : MobState.Alive), prototype);
                if (hasSoftCrit)
                    Assert.That(thresholds.CheckVitalDamage(target), Is.GreaterThanOrEqualTo(threshold!.Value));

                Assert.That(damage.GetTotalDamage(head) - headBefore, Is.EqualTo(expected), prototype);
                Assert.That(damage.GetAllDamage(head).DamageDict[Shock], Is.GreaterThanOrEqualTo(expected));
                Assert.That(damage.GetTotalDamage(torso), Is.EqualTo(torsoBefore));
                Assert.That(parts.FindBodyPart(target, BodyPartType.Head)?.Owner, Is.EqualTo(head));
                Assert.That(SEntMan.IsQueuedForDeletion(target), Is.False);
                Assert.That(SEntMan.EntityExists(target), Is.True);
                AssertForcedCrit(target);

                if (prototype == "TestEmotePunishmentBodyGib")
                {
                    damage.ChangeDamage(head, new DamageSpecifier(prototypes.Index(Shock), 1),
                        ignoreResistances: true, ignoreGlobalModifiers: true);
                    Assert.That(SEntMan.IsQueuedForDeletion(target) || !SEntMan.EntityExists(target), Is.True);
                }
            }

            var demon = SSpawnAtPosition("MinorDemonGuy", map.GridCoords);
            Assert.That(parts.FindBodyPart(demon, BodyPartType.Head), Is.Null);
            var prior = damage.GetTotalDamage(demon);
            Punish(demon);
            Assert.That(damage.GetTotalDamage(demon) - prior, Is.EqualTo((FixedPoint2) 50));
            Assert.That(SEntMan.EntityExists(demon), Is.True);
            Assert.That(SEntMan.IsQueuedForDeletion(demon), Is.False);

            // The ordinary total-damage threshold on this prototype gibs at 50.
            // Skipping the punitive event must not permanently consume that threshold.
            damage.ChangeDamage(demon, new DamageSpecifier(prototypes.Index(Shock), 1),
                ignoreResistances: true, ignoreGlobalModifiers: true);
            Assert.That(SEntMan.IsQueuedForDeletion(demon) || !SEntMan.EntityExists(demon), Is.True);
        });
    }

    private EntityUid SpawnInArea(EntProtoId mob, EntProtoId area, TestMapData map)
    {
        var marker = SSpawnAtPosition(area, map.GridCoords);
        var target = SSpawnAtPosition(mob, map.GridCoords);
        Assert.That(SEntMan.System<AreaSystem>().GetArea(target), Is.EqualTo(marker));
        return target;
    }

    private void Punish(EntityUid target)
    {
        var ev = new VocalEmoteSpamPunishmentEvent(target);
        SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
    }

    private void AssertForcedCrit(EntityUid target)
    {
        var stamina = SEntMan.System<SharedStaminaSystem>();
        Assert.That(SComp<StaminaComponent>(target).Critical, Is.True);
        Assert.That(SEntMan.HasComponent<StunnedComponent>(target), Is.True);
        Assert.That(stamina.GetForcedStamCritEnd(target), Is.EqualTo(SGameTiming.CurTime + TimeSpan.FromSeconds(8)));
        var statuses = SEntMan.System<StatusEffectsSystem>();
        Assert.That(statuses.TryGetEffectsEndTimeWithComp<StunnedStatusEffectComponent>(target, out var end), Is.True);
        Assert.That(end, Is.EqualTo(SGameTiming.CurTime + TimeSpan.FromSeconds(8)));
    }
}
