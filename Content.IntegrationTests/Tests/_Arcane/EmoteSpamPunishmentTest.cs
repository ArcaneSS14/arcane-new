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

    [Test]
    public async Task VocalEmotePunishmentEnforcesZoneDamageForcedCritAndCnsDeferral()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default, ipc = default, implant = default;

        await Server.WaitAssertion(() =>
        {
            var damage = SEntMan.System<DamageableSystem>();
            var parts = SEntMan.System<BodyPartSystem>();
            var thresholds = SEntMan.System<MobThresholdSystem>();
            var stamina = SEntMan.System<SharedStaminaSystem>();
            var prototypes = Server.ResolveDependency<IPrototypeManager>();

            // 1. Ordinary area: head-only Shock damage without triggering gib thresholds.
            foreach (var prototype in new[] { "MobHuman", "MobIPC" })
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
                Assert.That(damage.GetTotalDamage(head) - headBefore, Is.EqualTo(expected), prototype);
                Assert.That(damage.GetAllDamage(head).DamageDict[Shock], Is.GreaterThanOrEqualTo(expected));
                Assert.That(damage.GetTotalDamage(torso), Is.EqualTo(torsoBefore));
                Assert.That(SEntMan.IsQueuedForDeletion(target), Is.False);
                AssertForcedCrit(target);

                // External non-forced ExitStamCrit must not bypass active ForcedCriticalUntil.
                stamina.ExitStamCrit(target);
                Assert.That(SComp<StaminaComponent>(target).Critical, Is.True);
                Assert.That(stamina.GetForcedStamCritEnd(target), Is.Not.Null);
            }

            var demon = SSpawnAtPosition("MinorDemonGuy", map.GridCoords);
            var prior = damage.GetTotalDamage(demon);
            Punish(demon);
            Assert.That(damage.GetTotalDamage(demon) - prior, Is.EqualTo((FixedPoint2) 50));
            Assert.That(SEntMan.IsQueuedForDeletion(demon), Is.False);
            damage.ChangeDamage(demon, new DamageSpecifier(prototypes.Index(Shock), 1),
                ignoreResistances: true, ignoreGlobalModifiers: true);
            Assert.That(SEntMan.IsQueuedForDeletion(demon) || !SEntMan.EntityExists(demon), Is.True);

            // 2. Security/HoS area: no damage, ignores StunImmune/StamcritResist, defers CNS Rebooter.
            var hosMarker = SSpawnAtPosition("AreaOfficeHos", map.GridCoords);
            ipc = SSpawnAtPosition("MobIPC", map.GridCoords);
            Assert.That(SEntMan.System<AreaSystem>().GetArea(ipc), Is.EqualTo(hosMarker));
            var ipcDamage = damage.GetTotalDamage(ipc);
            Punish(ipc);
            Assert.That(damage.GetTotalDamage(ipc), Is.EqualTo(ipcDamage));
            AssertForcedCrit(ipc);
            SEntMan.DeleteEntity(hosMarker);

            human = SpawnInArea("MobHuman", "AreaBrigMed", map);
            SEntMan.RemoveComponent<BarotraumaComponent>(human);
            SEntMan.EnsureComponent<BreathingImmunityComponent>(human);
            var tags = SEntMan.System<TagSystem>();
            tags.TryAddTag(human, StunImmune);
            SEntMan.EnsureComponent<StamcritResistComponent>(human);
            implant = SSpawnAtPosition("CnsRebooterAugment", map.GridCoords);
            var rebooter = SComp<CnsRebooterComponent>(implant);
            rebooter.RebootDelay = TimeSpan.FromSeconds(0.1);
            rebooter.ProtectionDuration = TimeSpan.FromSeconds(0.2);
            var humanHead = parts.FindBodyPart(human, BodyPartType.Head)!.Value;
            Assert.That(parts.TryAddSlot(humanHead.AsNullable(), CnsSlot), Is.True);
            Assert.That(parts.InsertOrgan(humanHead.AsNullable(), implant), Is.True);

            var oldDamage = damage.GetTotalDamage(human);
            Punish(human);
            Assert.That(damage.GetTotalDamage(human), Is.EqualTo(oldDamage));
            AssertForcedCrit(human);
        });

        await RunSeconds(0.2f);
        await Server.WaitAssertion(() =>
        {
            // Automatic CNS reboot (0.1s delay) must remain deferred during forced stamcrit.
            Assert.That(SEntMan.HasComponent<StunnedComponent>(human), Is.True);
            Assert.That(SComp<CnsRebooterComponent>(implant).ProtectedUntil, Is.Null);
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
