using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common.Cloning;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Zombies;
using Content.Shared.Body;
using Content.Shared.Zombies;
using Content.Shared.Construction;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Trauma.Common.Knowledge;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Knowledge.Systems;
using Content.Trauma.Shared.Language.Systems;
using Content.Trauma.Common.Language;
using Content.Trauma.Common.Wizard;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

[TestOf(typeof(SharedKnowledgeSystem))]
public sealed class SkillChipReworkTest : GameTest
{
    private static readonly EntProtoId ExperimentalDock = "OrganNeurodockExperimental";
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId Translator = "BubblishTranslator";
    private static readonly EntProtoId Cell = "PowerCellMedium";
    private static readonly ProtoId<LanguagePrototype> Bubblish = "Bubblish";
    private static readonly EntProtoId Scalpel = "Scalpel";
    private static readonly EntProtoId Shooting = "ShootingKnowledge";
    private static readonly EntProtoId Engineering = "EngineeringKnowledge";
    private static readonly EntProtoId<OrganChipComponent> ShootingT2 = "SkillChipShootingT2";
    private static readonly EntProtoId<OrganChipComponent> ShootingT3 = "SkillChipShootingT3";
    private static readonly EntProtoId<OrganChipComponent> MedicalT2 = "SkillChipFirstAidT2";
    private static readonly EntProtoId<OrganChipComponent> SurgeryT2 = "SkillChipSurgeryT2";
    private static readonly EntProtoId<OrganChipComponent> EngineeringT2 = "SkillChipEngineeringT2";
    private static readonly ProtoId<LanguagePrototype> Codespeak = "Codespeak";

    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = null!;
    [SidedDependency(Side.Server)] private readonly SharedKnowledgeSystem _knowledge = null!;
    [SidedDependency(Side.Server)] private readonly SharedLanguageSystem _language = null!;
    [SidedDependency(Side.Server)] private readonly OrganChipSystem _chips = null!;
    [SidedDependency(Side.Server)] private readonly BodySystem _body = null!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _containers = null!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private readonly ItemSlotsSystem _slots = null!;
    [SidedDependency(Side.Server)] private readonly ItemToggleSystem _toggles = null!;

    [Test]
    public async Task RecomputedChipBonusesRespectCapacityMaxAndGroupedResistance()
    {
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawn(Human);
            _knowledge.SetRoleBonuses(mob, new Dictionary<EntProtoId, int> { [Shooting] = 2 },
                new Dictionary<SkillChipDebuffCategory, float> { [SkillChipDebuffCategory.Medical] = 0.5f });
            Assert.That(_chips.SetStartingNeurodock(mob, ExperimentalDock), Is.True);
            _chips.InstallChip(mob, MedicalT2);
            _chips.InstallChip(mob, SurgeryT2);
            Assert.That(_knowledge.GetKnowledgeLevel(mob, Shooting), Is.EqualTo(1));
            _chips.InstallChip(mob, EngineeringT2);
            Assert.That(_knowledge.GetKnowledgeLevel(mob, Shooting), Is.Zero, "half medical immunity does not apply to engineering");

            var dock = _body.GetOrgans<OrganChipContainerComponent>(mob)[0];
            foreach (var chip in dock.Comp.Container.ContainedEntities.ToArray())
            {
                Assert.That(_containers.Remove(chip, dock.Comp.Container), Is.True);
                SDel(chip);
            }
            Assert.That(_knowledge.GetKnowledgeLevel(mob, Shooting), Is.EqualTo(2), "removal must not leave negative drift");
            _chips.InstallChip(mob, ShootingT2);
            _chips.InstallChip(mob, ShootingT3);
            var brain = _knowledge.GetContainer(mob)!.Value;
            Assert.That(_knowledge.GetKnowledge(brain, Shooting)!.Value.Comp.TemporaryLevel, Is.EqualTo(3));
            SDel(mob);
        });
    }

    [Test]
    public async Task MindSwapReversesLearningAndRoleBonusesWithoutMovingChips()
    {
        await Server.WaitAssertion(() =>
        {
            var a = SSpawn(Human);
            var b = SSpawn(Human);
            var aBrain = _knowledge.GetContainer(a)!.Value;
            _knowledge.EnsureKnowledge(aBrain, Engineering, 2, popup: false);
            _knowledge.SetRoleBonuses(a, new Dictionary<EntProtoId, int> { [Engineering] = 1 },
                new Dictionary<SkillChipDebuffCategory, float> { [SkillChipDebuffCategory.Medical] = .5f });
            _knowledge.SetAntagBonuses(a, new Dictionary<EntProtoId, int> { [Engineering] = 2 });
            _chips.InstallChip(a, ShootingT2);

            var swap = new AfterMindSwappedEvent(a, b);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref swap);
            Assert.Multiple(() =>
            {
                Assert.That(_knowledge.GetKnowledgeLevel(a, Engineering), Is.Zero);
                Assert.That(_knowledge.GetKnowledgeLevel(b, Engineering), Is.EqualTo(5));
                Assert.That(_knowledge.GetKnowledgeLevel(a, Shooting), Is.EqualTo(2));
                Assert.That(_knowledge.GetKnowledgeLevel(b, Shooting), Is.Zero);
            });

            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref swap);
            Assert.That(_knowledge.GetKnowledgeLevel(a, Engineering), Is.EqualTo(5));
            Assert.That(_knowledge.GetKnowledgeLevel(a, Shooting), Is.EqualTo(2));
            SDel(a);
            SDel(b);
        });
    }

    [Test]
    public async Task UnderstandingDoesNotImplySpeaking()
    {
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawn(Human);
            Assert.That(_language.CanUnderstand(mob, Codespeak), Is.False);
            _language.AddLanguage(mob, Codespeak, addSpoken: false);
            Assert.That(_language.CanUnderstand(mob, Codespeak), Is.True);
            Assert.That(_language.CanSpeak(mob, Codespeak), Is.False);
            _language.AddLanguage(mob, Codespeak);
            Assert.That(_language.CanSpeak(mob, Codespeak), Is.True);
            SDel(mob);
        });
    }

    [Test]
    public async Task RoleBonusesReplaceAndAntagonistBonusesRemainIndependent()
    {
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawn(Human);
            _knowledge.SetRoleBonuses(mob, new Dictionary<EntProtoId, int> { [Shooting] = -1 },
                new Dictionary<SkillChipDebuffCategory, float>());
            _knowledge.SetAntagBonuses(mob, new Dictionary<EntProtoId, int> { [Shooting] = 2 });
            _chips.InstallChip(mob, EngineeringT2);
            Assert.That(_knowledge.GetKnowledgeLevel(mob, Shooting), Is.Zero, "Ninja: antag +2, role -1, chip -1");

            _knowledge.SetRoleBonuses(mob, new Dictionary<EntProtoId, int> { [Shooting] = 10 },
                new Dictionary<SkillChipDebuffCategory, float>());
            Assert.That(_knowledge.GetKnowledgeLevel(mob, Shooting), Is.EqualTo(5));

            _knowledge.ClearRoleBonuses(mob);
            Assert.That(_knowledge.GetKnowledgeLevel(mob, Shooting), Is.EqualTo(1));
            _knowledge.SetAntagBonuses(mob, new Dictionary<EntProtoId, int> { [Shooting] = 1 });
            Assert.That(_knowledge.GetKnowledgeLevel(mob, Shooting), Is.Zero, "replacement does not add to the previous slot");
            SDel(mob);
        });
    }

    [TestCase("Welder", "Welding")]
    [TestCase("Wrench", "Anchoring")]
    [TestCase("Screwdriver", "Screwing")]
    [TestCase("Crowbar", "Prying")]
    [TestCase("Wirecutter", "Cutting")]
    [TestCase("Multitool", "Pulsing")]
    public async Task EngineeringGateUsesEffectiveLevelAndSurgicalToolsAreExcluded(string tool, string quality)
    {
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawn(Human);
            var engineeringTool = SSpawn(tool);
            var scalpel = SSpawn(Scalpel);
            var gate = new MinimumConstructionSkill { Skill = Engineering, Level = 2 };
            Assert.That(gate.IsMet(_knowledge, mob), Is.False);
            _knowledge.SetRoleBonuses(mob, new Dictionary<EntProtoId, int> { [Engineering] = 1 },
                new Dictionary<SkillChipDebuffCategory, float>());
            Assert.That(gate.IsMet(_knowledge, mob), Is.False);
            _knowledge.SetAntagBonuses(mob, new Dictionary<EntProtoId, int> { [Engineering] = 1 });
            Assert.That(gate.IsMet(_knowledge, mob), Is.True);

            _knowledge.SetAntagBonuses(mob, new Dictionary<EntProtoId, int> { [Engineering] = 4 });
            ProtoId<ToolQualityPrototype>[] qualities = [new ProtoId<ToolQualityPrototype>(quality)];
            var common = new EngineeringToolDelayEvent(engineeringTool, qualities);
            SEntMan.EventBus.RaiseLocalEvent(mob, ref common);
            Assert.That(common.Multiplier, Is.EqualTo(0.7f).Within(0.0001f));
            var medical = new EngineeringToolDelayEvent(scalpel, qualities);
            SEntMan.EventBus.RaiseLocalEvent(mob, ref medical);
            Assert.That(medical.Multiplier, Is.EqualTo(1f));
            SDel(scalpel);
            SDel(engineeringTool);
            SDel(mob);
        });
    }

    [Test]
    public async Task ZombificationDoesNotReplaceAntagonistTraining()
    {
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawn(Human);
            _knowledge.SetAntagBonuses(mob, new Dictionary<EntProtoId, int> { [Shooting] = 4 });
            _zombies.ZombifyEntity(mob);
            Assert.That(SEntMan.HasComponent<ZombieComponent>(mob), Is.True);
            Assert.That(_knowledge.GetKnowledgeLevel(mob, Shooting), Is.EqualTo(4));
            SDel(mob);
        });
    }

    [TestCase("MobHuman")]
    [TestCase("MobSlimePerson")]
    public async Task CloneBodyEventTransfersSkillsButNotPhysicalChips(string species)
    {
        await Server.WaitAssertion(() =>
        {
            var original = SSpawn(species);
            var clone = SSpawn(species);
            var originalContainer = _knowledge.GetContainer(original)!.Value;
            if (species == "MobSlimePerson")
                Assert.That(originalContainer.Owner, Is.EqualTo(original));
            else
                Assert.That(originalContainer.Owner, Is.Not.EqualTo(original));

            _knowledge.EnsureKnowledge(originalContainer, Engineering, 2, popup: false);
            _knowledge.SetRoleBonuses(original, new Dictionary<EntProtoId, int> { [Engineering] = 1 },
                new Dictionary<SkillChipDebuffCategory, float> { [SkillChipDebuffCategory.Medical] = .5f });
            _knowledge.SetAntagBonuses(original, new Dictionary<EntProtoId, int> { [Engineering] = 1 });
            _chips.InstallChip(original, ShootingT2);

            var evt = new TransferredToCloneEvent(clone);
            SEntMan.EventBus.RaiseLocalEvent(original, ref evt);

            var cloneContainer = _knowledge.GetContainer(clone)!.Value;
            Assert.That(_knowledge.GetKnowledgeLevel(clone, Engineering), Is.EqualTo(4));
            Assert.That(cloneContainer.Comp.RoleBonuses[Engineering], Is.EqualTo(1));
            Assert.That(cloneContainer.Comp.AntagBonuses[Engineering], Is.EqualTo(1));
            Assert.That(cloneContainer.Comp.ChipDebuffResistances[SkillChipDebuffCategory.Medical], Is.EqualTo(.5f));
            Assert.That(_knowledge.GetKnowledgeLevel(clone, Shooting), Is.Zero);
            Assert.That(_knowledge.GetKnowledgeLevel(original, Shooting), Is.EqualTo(2));
            SDel(clone);
            SDel(original);
        });
    }

    [Test]
    public async Task TranslatorUsesCellAndRemovesItsLanguageOnToggleOff()
    {
        await Server.WaitAssertion(() =>
        {
            var mob = SSpawn(Human);
            var translator = SSpawn(Translator);
            var cell = SSpawn(Cell);
            Assert.That(_language.CanUnderstand(mob, Bubblish), Is.False);
            Assert.That(_hands.TryPickupAnyHand(mob, translator), Is.True);
            Assert.That(_slots.TryInsert(translator, "cell_slot", cell, mob), Is.True);
            Assert.That(_language.CanSpeak(mob, Bubblish), Is.True);
            Assert.That(_language.CanUnderstand(mob, Bubblish), Is.True);
            Assert.That(_toggles.TryDeactivate(translator, mob, predicted: false), Is.True);
            Assert.That(_language.CanUnderstand(mob, Bubblish), Is.False);
            Assert.That(_language.CanSpeak(mob, Bubblish), Is.False);
            SDel(mob);
        });
    }
}
