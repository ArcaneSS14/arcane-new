// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Arcane.Common.Medical.Skills;
using Content.Arcane.Shared.Surgery;
using Content.Medical.Shared.Surgery;
using Content.Medical.Shared.Surgery.Steps.Parts;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Standing;
using Content.Trauma.Common.Body.Part;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Systems;
using Content.Shared.Interaction;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class SurgeryCavityPortTest : GameTest
{
    private static readonly EntProtoId Surgery = "SurgeryKnowledge";

    [Test]
    public async Task ForgedScrewdriverOpensIpcShell()
    {
        var map = await Pair.CreateTestMap();
        EntityUid torso = default;
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            var patient = SSpawnAtPosition("MobIPC", map.GridCoords);
            var knowledge = Server.System<SharedKnowledgeSystem>();
            knowledge.EnsureKnowledge(knowledge.GetContainer(surgeon)!.Value, Surgery);
            torso = Server.System<BodySystem>().GetOrgan(patient, "Torso")!.Value;
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            var tool = SSpawnAtPosition("ForgedScrewdriver", map.GridCoords);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(surgeon, tool, checkActionBlocker: false), Is.True);
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, torso, surgeon,
                "SurgeryRoboticOpenShell", "SurgeryStepUnscrewShell", out var error), Is.True, error.ToString());
        });
        await Pair.RunTicksSync(60);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<IncisionOpenComponent>(torso), Is.True));
    }

    [Test]
    public async Task EmptyHandWithoutPlanWakesPatient()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SSpawnAtPosition("MobHuman", map.GridCoords);
            var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            Assert.That(Server.System<SleepingSystem>().TrySleeping(patient), Is.True);
            Assert.That(Server.System<SharedInteractionSystem>().InteractHand(user, patient), Is.True);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(patient), Is.False);
        });
    }

    [Test]
    public async Task SurgerySkillCanSpeedUpACappedStepWithoutChangingFailureRisk()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            var patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var torso = Server.System<BodySystem>().GetOrgan(patient, "Torso")!.Value;
            var step = SSpawnAtPosition("SurgeryStepInsertItem", map.GridCoords);
            var knowledge = Server.System<SharedKnowledgeSystem>();
            var brain = knowledge.GetContainer(surgeon)!.Value;
            var untrainedSkill = new GetSurgeryTimeMultiplierEvent(1f);
            SEntMan.EventBus.RaiseLocalEvent(surgeon, ref untrainedSkill);
            var untrained = new SurgeryStepTimingEvent(surgeon, patient, torso, 1f, 10f);
            SEntMan.EventBus.RaiseLocalEvent(step, ref untrained);

            knowledge.EnsureKnowledge(brain, Surgery, KnowledgeComponent.MaxSkillLevel);
            var expertSkill = new GetSurgeryTimeMultiplierEvent(1f);
            SEntMan.EventBus.RaiseLocalEvent(surgeon, ref expertSkill);
            var expert = new SurgeryStepTimingEvent(surgeon, patient, torso, 1f, 10f);
            SEntMan.EventBus.RaiseLocalEvent(step, ref expert);

            var conditions = Server.System<SurgeryConditionsSystem>();
            var cap = conditions.GetCappedDuration(1f, 10f / MathF.Max(conditions.GetSpeedModifier(surgeon, patient), 0.01f));
            Assert.That(untrained.Duration, Is.EqualTo(conditions.GetCappedDuration(1f, cap * untrainedSkill.Multiplier)).Within(0.001f));
            Assert.That(expert.Duration, Is.EqualTo(conditions.GetCappedDuration(1f, cap * expertSkill.Multiplier)).Within(0.001f));
            Assert.That(expert.FailureChance, Is.EqualTo(untrained.FailureChance));
        });
    }

    [Test]
    public async Task SwitchedOffItemCanBeImplantedWithoutActivatingIt()
    {
        var map = await Pair.CreateTestMap();
        EntityUid surgeon = default, patient = default, torso = default, item = default;
        await Server.WaitAssertion(() =>
        {
            surgeon = SSpawnAtPosition("MobHuman", map.GridCoords);
            patient = SSpawnAtPosition("MobHuman", map.GridCoords);
            var knowledge = Server.System<SharedKnowledgeSystem>();
            knowledge.EnsureKnowledge(knowledge.GetContainer(surgeon)!.Value, Surgery);
            torso = Server.System<BodySystem>().GetOrgan(patient, "Torso")!.Value;
            Server.System<StandingStateSystem>().Down(patient);
            SEntMan.EnsureComponent<IncisionOpenComponent>(torso);
            SEntMan.EnsureComponent<SkinRetractedComponent>(torso);
            SEntMan.EnsureComponent<BonesSawedComponent>(torso);
            SEntMan.EnsureComponent<BonesOpenComponent>(torso);
            SEntMan.EnsureComponent<OrgansIncisedComponent>(torso);
            SEntMan.EnsureComponent<CavityWidenedComponent>(torso);
            SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(surgeon).SpeedModifier = 100;
            item = SSpawnAtPosition("EnergySword", map.GridCoords);
            Assert.That(Server.System<ItemToggleSystem>().IsActivated(item), Is.False);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(surgeon, item, checkActionBlocker: false), Is.True);
            Assert.That(Server.System<SurgerySystem>().TryDoSurgeryStep(patient, torso, surgeon, "SurgeryInsertItem", "SurgeryStepInsertItem", out var error), Is.True, error.ToString());
        });
        await Pair.RunTicksSync(60);
        await Server.WaitAssertion(() =>
        {
            var cavity = new GetBodyPartCavityEvent();
            SEntMan.EventBus.RaiseLocalEvent(torso, ref cavity);
            Assert.That(cavity.Container, Is.Not.Null);
            Assert.That(cavity.Container!.ContainedEntity, Is.EqualTo(item));
            var knowledge = Server.System<SharedKnowledgeSystem>();
            var brain = knowledge.GetContainer(surgeon)!.Value;
            var practice = knowledge.GetKnowledge(brain, Surgery)!.Value.Comp;
            Assert.That(practice.LearnedLevel > 0 || practice.Experience > 0, Is.True,
                "A completed implantation must grant surgery practice.");
            Assert.That(Server.System<ItemToggleSystem>().IsActivated(item), Is.False);
        });
        // Completing extraction must release the empty-hand surgery plan.
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SleepingSystem>().TrySleeping(patient), Is.True);
            Assert.That(Server.System<SharedInteractionSystem>().InteractHand(surgeon, patient), Is.True);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(patient), Is.True);
        });
        await Pair.RunTicksSync(60);
        await Server.WaitAssertion(() =>
        {
            var cavity = new GetBodyPartCavityEvent();
            SEntMan.EventBus.RaiseLocalEvent(torso, ref cavity);
            Assert.That(cavity.Container!.ContainedEntity, Is.Null);
            Assert.That(Server.System<SharedHandsSystem>().TryGetActiveItem(surgeon, out var held), Is.True);
            Assert.That(held, Is.EqualTo(item));
            var plan = SComp<SurgeryPlanComponent>(surgeon);
            Assert.That(plan.Part, Is.Null);
            Assert.That(plan.Surgery, Is.Null);
        });
    }
}
