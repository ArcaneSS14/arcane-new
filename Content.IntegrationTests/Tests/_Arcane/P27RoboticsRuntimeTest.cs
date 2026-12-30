#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Arcane.Server.Silicons.Boris;
using Content.Goobstation.Shared.CustomLawboard;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Station.Systems;
using Content.Shared.Actions;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Lock;
using Content.Shared.Mind;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.Wires;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Common.Language;
using Content.Trauma.Common.Language.Components;
using Content.Trauma.Common.Language.Systems;
using Content.Trauma.Common.Silicons.Borgs;
using Content.Trauma.Shared.Knowledge.Components;
using Content.Trauma.Shared.Knowledge.Systems;
using Content.Trauma.Shared.Language.Components;
using Content.Trauma.Shared.Language.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class P27RoboticsRuntimeTest : InteractionTest
{
    private EntityCoordinates Center => MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));

    [Test]
    public async Task BorgRenameDoesNotAuthorizeSelfService()
    {
        await Server.WaitAssertion(() =>
        {
            var borg = SEntMan.SpawnAttachedTo("PlayerBorgBattery", Center);
            var chassis = SEntMan.GetComponent<BorgChassisComponent>(borg);
            var minds = SEntMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(null, "Borg rename test");
            minds.TransferTo(mind, borg);
            Assert.That(chassis.CanRenameSelf, Is.True);
            Assert.That(chassis.CanOpenSelfUi, Is.False);

            // Exercise the same subscriber and input-validation path as a network BUI message.
            void Send(EntityUid actor, Enum key, BoundUserInterfaceMessage message)
            {
                message.Actor = actor;
                SUiSys.RaiseUiMessage(borg, key, message);
            }

            var selection = BorgSwitchableTypeUiKey.SelectBorgType;
            Assert.That(SUiSys.TryOpenUi(borg, selection, borg), Is.True);
            Send(borg, selection, new BorgSelectTypeMessage("generic", "generic_default"));
            var modules = SEntMan.System<SharedBorgSystem>();
            var module = SEntMan.SpawnAttachedTo("BorgModuleCable", Center);
            Assert.That(modules.CanInsertModule(borg, module), Is.True);
            modules.InsertModule((borg, chassis), module);
            Assert.That(chassis.ModuleContainer.ContainedEntities, Does.Contain(module));
            var brain = chassis.BrainEntity;
            Assert.That(brain, Is.Not.Null);
            var cells = SEntMan.System<PowerCellSystem>();
            Assert.That(cells.HasBattery(borg), Is.True);

            var panel = SEntMan.GetComponent<WiresPanelComponent>(borg);
            SEntMan.System<LockSystem>().Unlock(borg, null);
            Assert.That(SEntMan.System<SharedWiresSystem>().TogglePanel(borg, panel, true), Is.True);
            var key = BorgUiKey.Key;
            Assert.That(SUiSys.TryOpenUi(borg, key, borg), Is.True);
            var names = SEntMan.System<NameModifierSystem>();
            Send(borg, key, new BorgSetNameBuiMessage("Rename only"));
            Assert.That(names.GetBaseName(borg), Is.EqualTo("Rename only"));
            Send(borg, key, new BorgRemoveModuleBuiMessage(SEntMan.GetNetEntity(module)));
            Send(borg, key, new BorgEjectBatteryBuiMessage());
            Send(borg, key, new BorgEjectBrainBuiMessage());
            Assert.That(chassis.ModuleContainer.ContainedEntities, Does.Contain(module));
            Assert.That(cells.HasBattery(borg), Is.True);
            Assert.That(chassis.BrainEntity, Is.EqualTo(brain));

            // The law window does not require input validation, but cannot dispatch maintenance messages.
            var laws = SiliconLawsUiKey.Key;
            Assert.That(SUiSys.TryOpenUi(borg, laws, borg), Is.True);
            Send(borg, laws, new BorgEjectBrainBuiMessage());
            Assert.That(chassis.BrainEntity, Is.EqualTo(brain));
            SUiSys.CloseUi(borg, laws, borg);
            SUiSys.CloseUi(borg, key, borg);

            var maintainer = SEntMan.SpawnAttachedTo("MobHuman", Center);
            Assert.That(SUiSys.TryOpenUi(borg, key, maintainer), Is.True);
            Send(maintainer, key, new BorgSetNameBuiMessage("Maintained"));
            Assert.That(names.GetBaseName(borg), Is.EqualTo("Maintained"));
            Send(maintainer, key, new BorgRemoveModuleBuiMessage(SEntMan.GetNetEntity(module)));
            Assert.That(chassis.ModuleContainer.ContainedEntities, Does.Not.Contain(module));
            Send(maintainer, key, new BorgEjectBatteryBuiMessage());
            Assert.That(cells.HasBattery(borg), Is.False);
            Send(maintainer, key, new BorgEjectBrainBuiMessage());
            Assert.That(chassis.BrainEntity, Is.Null);
            SUiSys.CloseUi(borg, key, maintainer);
        });
    }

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
            var languages = SEntMan.System<SharedLanguageSystem>();
            var borgProto = SEntMan.GetComponent<MetaDataComponent>(borg).EntityPrototype!;
            Assert.That(borgProto.TryGetComponent<LanguageSpeakerComponent>(out var stock), Is.True);
            var nativeSpoken = stock!.Speaks;
            var nativeUnderstood = stock.Understands;
            var coreSpoken = languages.GetSpokenLanguages(brain).ToArray();
            var coreUnderstood = languages.GetUnderstoodLanguages(brain).ToArray();

            void AssertStockLanguages()
            {
                Assert.That(languages.GetSpokenLanguages(borg), Is.SupersetOf(nativeSpoken));
                Assert.That(languages.GetUnderstoodLanguages(borg), Is.SupersetOf(nativeUnderstood));
            }

            var knowledge = SEntMan.System<SharedKnowledgeSystem>();
            Assert.That(knowledge.GetContainer(borg), Is.Null);
            AssertStockLanguages();

            // Own the two language inputs used for source-isolation checks.
            var grant = SEntMan.GetComponent<KnowledgeGrantOnWearComponent>(borg);
            var probes = new List<(EntProtoId Skill, ProtoId<LanguagePrototype> Language)>();
            foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (prototype.Abstract || !prototype.TryGetComponent<LanguageKnowledgeComponent>(out var language) ||
                    nativeSpoken.Contains(language.LanguageId) || nativeUnderstood.Contains(language.LanguageId) ||
                    language.LanguageId == CommonLanguageSystem.UniversalPrototype ||
                    language.LanguageId == CommonLanguageSystem.PsychomanticPrototype ||
                    language.LanguageId == CommonLanguageSystem.FallbackLanguagePrototype ||
                    probes.Any(probe => probe.Language == language.LanguageId))
                    continue;

                var skill = knowledge.LanguageUnit(language.LanguageId);
                if (skill.Id != prototype.ID)
                    continue;
                probes.Add((skill, language.LanguageId));
                if (probes.Count == 2)
                    break;
            }

            Assert.That(probes, Has.Count.EqualTo(2));
            var overlap = probes[0].Language;
            var externalLanguage = probes[1].Language;
            // Adjust only this fixture's grant before inserting the board or creating a holder.
            knowledge.AddGrantedSkills((borg, grant), borg, new Dictionary<EntProtoId, int>
            {
                [probes[0].Skill] = 2 - grant.Skills.GetValueOrDefault(probes[0].Skill),
                [probes[1].Skill] = -grant.Skills.GetValueOrDefault(probes[1].Skill),
            });
            Assert.That(knowledge.GetContainer(borg), Is.Null);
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

            var radio = SEntMan.GetComponent<ActiveRadioComponent>(borg);
            var channels = radio.Channels.ToArray();
            Assert.That(boris.TryControl(brain, borg), Is.True);
            Assert.That(minds.TryGetMind(borg, out var controlled, out _) && controlled == aiMind.Owner, Is.True);
            Assert.That(minds.TryGetMind(brain, out _, out _), Is.False);
            var projectedSpoken = new HashSet<ProtoId<LanguagePrototype>>();
            var projectedUnderstood = new HashSet<ProtoId<LanguagePrototype>>();
            var nonLanguageSkills = new List<EntProtoId>();
            foreach (var (skill, level) in grant.Skills)
            {
                if (!SProtoMan.Index(skill).TryGetComponent<LanguageKnowledgeComponent>(out var language))
                {
                    nonLanguageSkills.Add(skill);
                    continue;
                }

                if (level >= 1)
                    projectedUnderstood.Add(language.LanguageId);
                if (level >= 2)
                    projectedSpoken.Add(language.LanguageId);
            }

            var temporarySpoken = projectedSpoken.Except(nativeSpoken).ToArray();
            var temporaryUnderstood = projectedUnderstood.Except(nativeUnderstood).ToArray();
            Assert.That(temporarySpoken, Does.Contain(overlap));
            Assert.That(temporaryUnderstood, Does.Contain(overlap));
            Assert.That(projectedSpoken, Does.Not.Contain(externalLanguage));
            Assert.That(projectedUnderstood, Does.Not.Contain(externalLanguage));

            void AssertProjection()
            {
                AssertStockLanguages();
                Assert.That(languages.GetSpokenLanguages(borg), Is.SupersetOf(projectedSpoken));
                Assert.That(languages.GetUnderstoodLanguages(borg), Is.SupersetOf(projectedUnderstood));
                foreach (var skill in nonLanguageSkills)
                    Assert.That(knowledge.GetKnowledge(target: borg, skill)?.Comp.EquipmentLevel ?? 0, Is.Zero);
            }

            void AssertProjectionRemoved(ProtoId<LanguagePrototype>? retained = null)
            {
                AssertStockLanguages();
                foreach (var language in temporarySpoken)
                    if (retained is null || language != retained.Value)
                        Assert.That(languages.CanSpeak(borg, language), Is.False);
                foreach (var language in temporaryUnderstood)
                    if (retained is null || language != retained.Value)
                        Assert.That(languages.CanUnderstand(borg, language), Is.False);
            }

            AssertProjection();
            Assert.That(knowledge.GetContainer(borg)?.Comp.Container, Is.Not.Null);
            Assert.That(SEntMan.HasComponent<KnowledgeContainerComponent>(board), Is.False);
            Assert.That(languages.GetSpokenLanguages(borg).Intersect(coreSpoken.Except(nativeSpoken).Except(projectedSpoken)), Is.Empty);
            Assert.That(languages.GetUnderstoodLanguages(borg).Intersect(coreUnderstood.Except(nativeUnderstood).Except(projectedUnderstood)), Is.Empty);
            Assert.That(languages.CanSpeak(borg, externalLanguage) || languages.CanUnderstand(borg, externalLanguage), Is.False);
            languages.AddLanguage(borg, externalLanguage);
            Assert.That(languages.CanSpeak(borg, externalLanguage) && languages.CanUnderstand(borg, externalLanguage), Is.True);
            languages.RemoveLanguage(borg, externalLanguage);
            Assert.That(languages.CanSpeak(borg, externalLanguage) || languages.CanUnderstand(borg, externalLanguage), Is.False);
            languages.AddLanguage(borg, externalLanguage);

            // Removing a separate grant must not revoke the active board's projection.
            languages.AddLanguage(borg, overlap);
            languages.RemoveLanguage(borg, overlap);
            AssertProjection();
            var back = actions.GetActions(borg).Single(action => SEntMan.GetComponent<MetaDataComponent>(action).EntityPrototype?.ID == "ActionBackToBorisCore");
            Assert.That(actions.PerformAction(borg, back), Is.True);
            Assert.That(actions.GetActions(borg).Any(action => action.Owner == back.Owner), Is.False);
            Assert.That(knowledge.GetContainer(borg)?.Comp.Container, Is.Not.Null);
            AssertProjectionRemoved();
            Assert.That(languages.CanSpeak(borg, externalLanguage) && languages.CanUnderstand(borg, externalLanguage), Is.True);

            var otherMind = minds.CreateMind(null, "Boris test occupant");
            minds.TransferTo(otherMind, borg);
            Assert.That(boris.TryControl(brain, borg), Is.False);
            Assert.That(minds.TryGetMind(borg, out var occupant, out _) && occupant == otherMind.Owner, Is.True);
            AssertStockLanguages();
            minds.TransferTo(otherMind, null, createGhost: false);

            Assert.That(boris.TryControl(brain, borg), Is.True);
            Assert.That(actions.GetActions(borg).Count(action => action.Owner == back.Owner), Is.EqualTo(1));
            AssertProjection();
            languages.AddLanguage(borg, overlap);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(board, out var slot), Is.True);
            Assert.That(containers.Remove(board, slot!), Is.True);
            Assert.That(minds.TryGetMind(brain, out var returned, out _) && returned == aiMind.Owner, Is.True);
            Assert.That(minds.TryGetMind(borg, out _, out _), Is.False);
            Assert.That(knowledge.GetContainer(borg)?.Comp.Container, Is.Not.Null);
            AssertProjectionRemoved(overlap);
            Assert.That(languages.CanSpeak(borg, overlap) && languages.CanUnderstand(borg, overlap), Is.True);
            Assert.That(languages.CanSpeak(borg, externalLanguage) && languages.CanUnderstand(borg, externalLanguage), Is.True);
            foreach (var skill in nonLanguageSkills)
                Assert.That(knowledge.GetKnowledge(target: borg, skill)?.Comp.EquipmentLevel ?? 0, Is.Zero);
            Assert.That(languages.GetSpokenLanguages(brain), Is.SupersetOf(coreSpoken));
            Assert.That(languages.GetUnderstoodLanguages(brain), Is.SupersetOf(coreUnderstood));
            Assert.That(radio.Channels, Is.EquivalentTo(channels));
            Assert.That(SEntMan.GetComponent<StationAiCoreComponent>(core).Remote, Is.True);
        });
    }
}
