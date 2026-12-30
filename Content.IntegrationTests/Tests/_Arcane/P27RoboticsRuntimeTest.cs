#nullable enable
using System.Linq;
using Content.Arcane.Server.Silicons.Boris;
using Content.Goobstation.Shared.CustomLawboard;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Station.Systems;
using Content.Shared.Actions;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Lock;
using Content.Shared.Mind;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.Wires;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Language;
using Content.Trauma.Common.Silicons.Borgs;
using Content.Trauma.Shared.Knowledge.Systems;
using Content.Trauma.Shared.Language.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class P27RoboticsRuntimeTest : InteractionTest
{
    private EntityCoordinates Center => MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));

    [Test]
    public async Task BorisRejectsAnotherStationAndOccupiedShellAndReturnsOnBoardRemoval()
    {
        await Server.WaitAssertion(() =>
        {
            var stations = SEntMan.System<ServerStationSystem>();
            var station = SEntMan.SpawnAttachedTo("TestStation", Center);
            var otherStation = SEntMan.SpawnAttachedTo("TestStation", Center);
            stations.AddGridToStation(station, MapData.Grid);

            var core = SEntMan.SpawnAttachedTo("PlayerStationAiEmpty", Center);
            var brain = SEntMan.SpawnAttachedTo("StationAiBrain", Center);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(core, StationAiCoreComponent.Container, brain, user: null), Is.True);
            var actions = SEntMan.System<SharedActionsSystem>();
            Assert.That(actions.GetActions(brain).Any(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "ActionOpenBorisDevices"), Is.True);
            var minds = SEntMan.System<SharedMindSystem>();
            var aiMind = minds.CreateMind(null, "Boris test AI");
            minds.TransferTo(aiMind, brain);
            var borg = SEntMan.SpawnAttachedTo("BorgChassisGeneric", Center);
            var battery = SEntMan.SpawnAttachedTo("PowerCellHigh", Center);
            var panel = SEntMan.GetComponent<WiresPanelComponent>(borg);
            SEntMan.System<LockSystem>().Unlock(borg, null);
            Assert.That(SEntMan.System<SharedWiresSystem>().TogglePanel(borg, panel, true), Is.True);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(borg, "cell_slot", battery, user: null), Is.True);

            var board = SEntMan.SpawnAttachedTo("AiRemoteBrain", Center);
            var install = new BorgChassisInteractAfterEvent(borg, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(board, ref install);
            Assert.That(install.Handled, Is.True);
            var tracker = SEntMan.AddComponent<StationTrackerComponent>(borg);
            stations.SetStation((borg, tracker), otherStation);
            var boris = SEntMan.System<BorisSystem>();
            Assert.That(boris.TryControl(brain, borg), Is.False);
            stations.SetStation((borg, tracker), station);

            var languages = SEntMan.System<SharedLanguageSystem>();
            ProtoId<LanguagePrototype> crewLanguage = "Draconic";
            ProtoId<LanguagePrototype> coreLanguage = "DroneTalk";
            ProtoId<LanguagePrototype> externalLanguage = "Cat";
            ProtoId<LanguagePrototype> externalCrewLanguage = "Schechi";
            ProtoId<LanguagePrototype>[] stockLanguages = ["Dwarvish", "Karshan"];
            void AssertStockLanguages()
            {
                foreach (var language in stockLanguages)
                {
                    Assert.That(languages.CanSpeak(borg, language), Is.True, $"Missing spoken stock language {language}.");
                    Assert.That(languages.CanUnderstand(borg, language), Is.True, $"Missing understood stock language {language}.");
                }
            }

            EntProtoId shootingSkill = "ShootingKnowledge";
            var knowledge = SEntMan.System<SharedKnowledgeSystem>();
            Assert.That(knowledge.GetContainer(borg), Is.Null);
            AssertStockLanguages();
            Assert.That(languages.CanSpeak(borg, crewLanguage), Is.False);
            var radio = SEntMan.GetComponent<ActiveRadioComponent>(borg);
            var channels = radio.Channels.ToArray();
            Assert.That(boris.TryControl(brain, borg), Is.True);
            Assert.That(minds.TryGetMind(borg, out var controlled, out _) && controlled == aiMind.Owner, Is.True);
            Assert.That(minds.TryGetMind(brain, out _, out _), Is.False);
            Assert.That(languages.CanSpeak(borg, crewLanguage) && languages.CanUnderstand(borg, crewLanguage), Is.True);
            AssertStockLanguages();
            Assert.That(languages.CanSpeak(borg, coreLanguage), Is.False);
            Assert.That(knowledge.GetContainer(borg)?.Comp.Container, Is.Not.Null);
            Assert.That(SEntMan.HasComponent<KnowledgeContainerComponent>(board), Is.False);
            Assert.That(knowledge.GetKnowledge(target: borg, shootingSkill)?.Comp.EquipmentLevel ?? 0, Is.Zero);

            // External grants, including one overlapping the chassis grant, must survive the return.
            languages.AddLanguage(borg, externalLanguage);
            Assert.That(languages.CanSpeak(borg, externalLanguage) && languages.CanUnderstand(borg, externalLanguage), Is.True);
            languages.RemoveLanguage(borg, externalLanguage);
            Assert.That(languages.CanSpeak(borg, externalLanguage) || languages.CanUnderstand(borg, externalLanguage), Is.False);
            AssertStockLanguages();
            languages.AddLanguage(borg, externalLanguage);
            languages.AddLanguage(borg, externalCrewLanguage);
            var back = actions.GetActions(borg).Single(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "ActionBackToBorisCore");
            Assert.That(actions.PerformAction(borg, back), Is.True);
            Assert.That(actions.GetActions(borg).Any(action => action.Owner == back.Owner), Is.False);
            Assert.That(knowledge.GetContainer(borg)?.Comp.Container, Is.Not.Null);
            AssertStockLanguages();
            Assert.That(languages.CanSpeak(borg, crewLanguage) || languages.CanUnderstand(borg, crewLanguage), Is.False);
            Assert.That(languages.CanSpeak(borg, externalLanguage) && languages.CanUnderstand(borg, externalLanguage), Is.True);
            Assert.That(languages.CanSpeak(borg, externalCrewLanguage) && languages.CanUnderstand(borg, externalCrewLanguage), Is.True);

            var otherMind = minds.CreateMind(null, "Boris test occupant");
            minds.TransferTo(otherMind, borg);
            Assert.That(boris.TryControl(brain, borg), Is.False);
            Assert.That(minds.TryGetMind(borg, out var occupant, out _) && occupant == otherMind.Owner, Is.True);
            AssertStockLanguages();
            minds.TransferTo(otherMind, null, createGhost: false);

            Assert.That(boris.TryControl(brain, borg), Is.True);
            Assert.That(actions.GetActions(borg).Count(action => action.Owner == back.Owner), Is.EqualTo(1));
            Assert.That(languages.CanSpeak(borg, crewLanguage), Is.True);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(board, out var slot), Is.True);
            Assert.That(containers.Remove(board, slot!), Is.True);
            Assert.That(minds.TryGetMind(brain, out var returned, out _) && returned == aiMind.Owner, Is.True);
            Assert.That(minds.TryGetMind(borg, out _, out _), Is.False);
            Assert.That(knowledge.GetContainer(borg)?.Comp.Container, Is.Not.Null);
            AssertStockLanguages();
            Assert.That(languages.CanSpeak(borg, crewLanguage) || languages.CanUnderstand(borg, crewLanguage), Is.False);
            Assert.That(languages.CanSpeak(borg, externalLanguage) && languages.CanUnderstand(borg, externalLanguage), Is.True);
            Assert.That(languages.CanSpeak(borg, externalCrewLanguage) && languages.CanUnderstand(borg, externalCrewLanguage), Is.True);
            Assert.That(knowledge.GetKnowledge(target: borg, shootingSkill)?.Comp.EquipmentLevel ?? 0, Is.Zero);
            Assert.That(languages.CanSpeak(brain, coreLanguage), Is.True);
            Assert.That(radio.Channels, Is.EquivalentTo(channels));
            Assert.That(SEntMan.GetComponent<StationAiCoreComponent>(core).Remote, Is.True);
        });
    }
}
