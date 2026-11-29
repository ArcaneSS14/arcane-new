// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Shared.Medical.Heart;
using Content.Arcane.Shared.Surgery;
using Content.Medical.Shared.Body;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Medical.Shared.Traumas;
using Content.Medical.Common.Body;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Medical;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class BrainDeathPortTest : GameTest
{
    [Test]
    public async Task DeadBrainStaysInSkullAndNeurosurgeryRestoresRevival()
    {
        var map = await Pair.CreateTestMap();
        EntityUid patient = default, surgeon = default, brain = default;
        await Server.WaitAssertion(() =>
        {
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            brain = Server.System<BodySystem>().GetOrgan(patient, "Brain")!.Value;
            Assert.That(SComp<InternalChildOrganComponent>(brain).IntegrityCap, Is.EqualTo(FixedPoint2.New(200)));
            DamageBrain(patient, brain);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(brain), Is.True);
            Assert.That(Server.System<BodySystem>().GetOrgan(patient, "Brain"), Is.EqualTo(brain));
            Assert.That(SComp<InternalChildOrganComponent>(brain).OrganIntegrity, Is.EqualTo(FixedPoint2.Zero));
            Assert.That(SHasComp<SurgicalBrainDeathComponent>(patient), Is.True);
            Assert.That(SHasComp<DebrainedComponent>(patient), Is.True);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.EqualTo(MobState.Dead));
            Server.System<MobStateSystem>().ChangeMobState(patient, MobState.Alive);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.EqualTo(MobState.Dead));
            Shock(patient, surgeon);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.EqualTo(MobState.Dead));

            var head = Server.System<BodySystem>().GetOrgan(patient, "Head")!.Value;
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, head, surgeon, "SurgeryBrainRevival", "SurgeryStepShockBrain", out _), Is.False);
            SEntMan.EnsureComponent<IncisionOpenComponent>(head);
            SEntMan.EnsureComponent<SkinRetractedComponent>(head);
            SEntMan.EnsureComponent<BleedersClampedComponent>(head);
            SEntMan.EnsureComponent<BonesSawedComponent>(head);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            var hemostat = SSpawnAtPosition("Hemostat", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(surgeon, hemostat, checkActionBlocker: false), Is.True);
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, head, surgeon, "SurgeryTreatBrain", "SurgeryStepTreatBrain", out var error), Is.True, error.ToString());
        });
        await Pair.RunTicksSync(180);
        await Server.WaitAssertion(() =>
        {
            var organ = SComp<InternalChildOrganComponent>(brain);
            Assert.That(organ.OrganIntegrity, Is.EqualTo(organ.IntegrityCap));
            Assert.That(SHasComp<SurgicalBrainDeathComponent>(patient), Is.False);
            Assert.That(SHasComp<DebrainedComponent>(patient), Is.False);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.EqualTo(MobState.Dead));
            Shock(patient, surgeon);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.Not.EqualTo(MobState.Dead));
        });
    }

    [Test]
    public async Task DeadBrainFollowsTransplantAndHealingDoesNotReviveItsFormerBody()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var former = SSpawnAtPosition("MobHuman", map.GridCoords);
            var recipient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var bodies = Server.System<BodySystem>();
            var deadBrain = bodies.GetOrgan(former, "Brain")!.Value;
            var healthyBrain = bodies.GetOrgan(recipient, "Brain")!.Value;
            DamageBrain(former, deadBrain);
            Assert.That(bodies.RemoveOrgan(former, deadBrain), Is.True);
            Assert.That(SHasComp<SurgicalBrainDeathComponent>(former), Is.False);
            Assert.That(SHasComp<DebrainedComponent>(former), Is.True);
            Assert.That(bodies.RemoveOrgan(recipient, healthyBrain), Is.True);
            var head = bodies.GetOrgan(recipient, "Head")!.Value;
            Assert.That(Server.System<BodyPartSystem>().InsertOrgan(head, deadBrain), Is.True);
            Assert.That(SComp<SurgicalBrainDeathComponent>(recipient).Brain, Is.EqualTo(deadBrain));
            Assert.That(SComp<MobStateComponent>(recipient).CurrentState, Is.EqualTo(MobState.Dead));

            Assert.That(Server.System<TraumaSystem>().TryChangeOrganDamageModifier(deadBrain, FixedPoint2.New(-50), former, "BrainDeathTest"), Is.True);
            Assert.That(SHasComp<SurgicalBrainDeathComponent>(recipient), Is.False);
            Assert.That(SHasComp<DebrainedComponent>(recipient), Is.False);
            Assert.That(SHasComp<DebrainedComponent>(former), Is.True);
            Assert.That(SComp<MobStateComponent>(former).CurrentState, Is.EqualTo(MobState.Dead));
        });
    }

    private void DamageBrain(EntityUid patient, EntityUid brain)
    {
        Assert.That(Server.System<TraumaSystem>().TryCreateOrganDamageModifier(brain, SComp<InternalChildOrganComponent>(brain).IntegrityCap, patient, "BrainDeathTest"), Is.True);
    }

    [Test]
    public async Task RejuvenationRepairsBrainAndClearsBrainDeath()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var brain = Server.System<BodySystem>().GetOrgan(patient, "Brain")!.Value;
            DamageBrain(patient, brain);
            Assert.That(SHasComp<SurgicalBrainDeathComponent>(patient), Is.True);
            Server.System<Content.Shared.Administration.Systems.RejuvenateSystem>().PerformRejuvenate(patient);
            Assert.That(SComp<InternalChildOrganComponent>(brain).OrganIntegrity, Is.EqualTo(FixedPoint2.New(200)));
            Assert.That(SHasComp<SurgicalBrainDeathComponent>(patient), Is.False);
            Assert.That(SHasComp<DebrainedComponent>(patient), Is.False);
            Assert.That(SComp<MobStateComponent>(patient).CurrentState, Is.Not.EqualTo(MobState.Dead));
        });
    }

    private void Shock(EntityUid patient, EntityUid surgeon)
    {
        var defib = SSpawnAtPosition("DefibrillatorCompact", SComp<TransformComponent>(surgeon).Coordinates);
        Assert.That(Server.System<ItemToggleSystem>().TryActivate(defib), Is.True);
        var hearts = Server.System<HeartRateSystem>();
        var heart = hearts.GetHeart(patient)!.Value;
        hearts.SetRate(heart.Owner, heart.Comp!, 0, true);
        Server.System<SharedDefibrillatorSystem>().Zap(defib, patient, surgeon);
    }
}
