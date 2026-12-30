using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Humanoid.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Station.Systems;
using Content.Trauma.Common.Language;
using Content.Trauma.Common.Language.Components;
using Content.Trauma.Shared.Language.Components;
using Content.Trauma.Shared.Language.Systems;
using Content.Trauma.Shared.Body.Chips;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    [SidedDependency(Side.Server)] private readonly SharedLanguageSystem _languages = null!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = null!;
    [SidedDependency(Side.Server)] private readonly ItemToggleSystem _toggles = null!;
    private static readonly EntProtoId KarshanSkill = "LanguageKarshan";
    private static readonly ProtoId<LanguagePrototype> Karshan = "Karshan";
    private readonly EntProtoId _translator = "TestArcanePracticeTranslator";
    private readonly EntProtoId<OrganChipComponent> _languageChip = "TestArcanePracticeLanguageChip";

    [TestPrototypes]
    private const string LanguagePrototypes = """
- type: playTimeTracker
  id: TestArcanePracticeCorporateTracker

- type: playTimeTracker
  id: TestArcanePracticePlainTracker

- type: job
  id: TestArcanePracticeCorporateJob
  name: job-name-passenger
  setPreference: false
  playTimeTracker: TestArcanePracticeCorporateTracker
  special:
  - !type:AddComponentSpecial
    components:
    - type: KnowledgeGrant
      skills:
        LanguageCorporateCodespeak: 2

- type: job
  id: TestArcanePracticePlainJob
  name: job-name-passenger
  setPreference: false
  playTimeTracker: TestArcanePracticePlainTracker

- type: randomHumanoidSettings
  id: TestArcanePracticeCorporateHumanoid
  speciesWhitelist: Human
  components:
  - type: KnowledgeGrant
    skills:
      LanguageCorporateCodespeak: 2

- type: randomHumanoidSettings
  id: TestArcanePracticePlainHumanoid
  speciesWhitelist: Human

- type: entity
  parent: [TranslatorPoweredBase]
  id: TestArcanePracticeTranslator
  components:
  - type: HandheldTranslator
    spoken: [TauCetiBasic, Karshan]
    understood: [TauCetiBasic, Karshan]
    requires: [TauCetiBasic, Karshan]

- type: entity
  parent: [BaseArcaneSkillChip]
  id: TestArcanePracticeLanguageChip
  components:
  - type: OrganChip
    parents: [Neurodock]
  - type: SkillChipModifiers
    skills:
      LanguageKarshan: 2
""";
    private static readonly EntProtoId Cell = "PowerCellHigh";

    [Test]
    public async Task JobAndRandomHumanoidLanguageGrantsRespectTheConfiguredSpecial()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var spawning = SEntMan.System<StationSpawningSystem>();
            foreach (var (job, expected) in new[] { ("TestArcanePracticeCorporateJob", true), ("TestArcanePracticePlainJob", false) })
            {
                var mob = SSpawn(Human);
                spawning.DoJobSpecials(job, mob);
                CheckLanguage(mob, job, expected);
                SDel(mob);
            }

            var humanoids = SEntMan.System<RandomHumanoidSystem>();
            foreach (var (settings, expected) in new[] { ("TestArcanePracticeCorporateHumanoid", true), ("TestArcanePracticePlainHumanoid", false) })
            {
                var mob = humanoids.SpawnRandomHumanoid(settings, map.GridCoords, "Corporate codespeak test");
                CheckLanguage(mob, settings, expected);
                SDel(mob);
            }
        });

        void CheckLanguage(EntityUid mob, string role, bool expected)
        {
            ProtoId<LanguagePrototype> language = "CorporateCodespeak";
            var speaker = SComp<LanguageSpeakerComponent>(mob);
            Assert.That(_languages.CanUnderstand(mob, language), Is.EqualTo(expected), role);
            if (expected)
                Assert.That(speaker.Speaks, Does.Contain(language), role);
            else
                Assert.That(speaker.Speaks, Does.Not.Contain(language), role);
            Assert.That(speaker.Speaks, Does.Contain(new ProtoId<LanguagePrototype>("TauCetiBasic")), role);
        }
    }

    [Test]
    public async Task LanguageLevelsSeparateUnderstandingFromSpeech()
    {
        foreach (var (level, understands, speaks) in new[] { (0, false, false), (1, true, false), (2, true, true) })
        {
            await Server.WaitPost(() =>
            {
                var user = SSpawn(Human);
                var unit = _knowledge.EnsureKnowledge(_knowledge.GetContainer(user)!.Value, KarshanSkill, level)!.Value;
                _knowledge.UpdateEntityLanguages((user, SComp<LanguageSpeakerComponent>(user)));
                Assert.That(_languages.CanUnderstand(user, Karshan), Is.EqualTo(understands));
                if (speaks)
                    Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Contain(Karshan));
                else
                    Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Not.Contain(Karshan));
                Assert.That(SComp<LanguageKnowledgeComponent>(unit).Level, Is.EqualTo(level));
            });
        }
    }

    [Test]
    public async Task PoweredTranslatorStillGrantsTemporaryLanguagesToKnowledgeHolder()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var translator = SSpawn(_translator);
            var cell = SSpawn(Cell);
            Assert.That(_containers.Insert(cell, _containers.GetContainer(translator, "cell_slot")), Is.True);
            Assert.That(_hands.TryPickupAnyHand(user, translator), Is.True);
            _toggles.TryActivate(translator, user);
            _languages.UpdateEntityLanguages(user);
            Assert.That(_languages.CanUnderstand(user, Karshan), Is.True);
            Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Contain(Karshan));
            Assert.That(_knowledge.GetKnowledge(_knowledge.GetContainer(user)!.Value, KarshanSkill), Is.Null,
                "A translator must not permanently teach a language");
            Assert.That(_toggles.TryDeactivate(translator, user), Is.True);
            Assert.That(_languages.CanUnderstand(user, Karshan), Is.False);
            Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Not.Contain(Karshan));
        });
    }

    [Test]
    public async Task NativeCommonDoesNotOccupyAChipSlotAndLanguageChipsAreReversible()
    {
        await Server.WaitPost(() =>
        {
            var user = SSpawn(Human);
            var brain = _knowledge.GetContainer(user)!.Value;
            Assert.That(_neurodocks.SetStartingDock(user, _testDock), Is.Not.Null);
            var dock = SComp<OrganChipContainerComponent>(Dock(user)).Container;
            Assert.That(_languages.CanUnderstand(user, new ProtoId<LanguagePrototype>("TauCetiBasic")), Is.True);
            var initialCount = dock.Count;
            Assert.That(initialCount, Is.Zero);
            var chip = Install(user, _languageChip);
            Assert.That(dock.Count, Is.EqualTo(initialCount + 1));
            Assert.That(_languages.CanUnderstand(user, Karshan), Is.True);
            Assert.That(SComp<LanguageSpeakerComponent>(user).Speaks, Does.Contain(Karshan));
            RemoveChip(user, chip);
            Assert.That(dock.Count, Is.EqualTo(initialCount));
            Assert.That(_languages.CanUnderstand(user, Karshan), Is.False);
            Assert.That(_knowledge.GetKnowledge(brain, KarshanSkill), Is.Null);
            SDel(chip);
        });
    }
}
