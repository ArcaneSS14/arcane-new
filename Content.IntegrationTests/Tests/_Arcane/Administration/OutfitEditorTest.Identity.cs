using System.Linq;
using Content.Server.Access.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class OutfitEditorTest
{
    [Test]
    public async Task OutfitCardDraftExpandsNativeAccessGroups()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var editor = OpenEditor(net, promote: true);
            var draft = editor.InspectPdaCard(target, "UniversalIDCard", worn: false);
            var installed = SEntMan.SpawnAttachedTo("UniversalIDCard", SEntMan.GetCoordinates(PlayerCoords));
            var installedTags = SEntMan.System<AccessSystem>().TryGetTags(installed);
            Assert.That(draft, Is.Not.Null);
            Assert.That(installedTags, Is.Not.Null);
            Assert.That(draft!.Access, Is.EquivalentTo(installedTags));
            Assert.That(draft.Access.Select(tag => tag.Id), Does.Contain("Chemistry"));
            editor.Close();
        });
        await RunTicks(15);
    }

    [Test]
    public async Task OutfitCardDraftUsesExtendedAccessOnTargetsStation()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var station = SEntMan.SpawnAttachedTo("TestStation", coords);
            var stationSystem = SEntMan.System<ServerStationSystem>();
            stationSystem.AddGridToStation(station, MapData.Grid);
            var jobs = SEntMan.EnsureComponent<StationJobsComponent>(station);
            Assert.That(stationSystem.GetOwningStation(target), Is.EqualTo(station));

            var editor = OpenEditor(net, promote: true);
            jobs.ExtendedAccess = false;
            var regular = editor.InspectPdaCard(target, "MedicalIDCard", worn: false);
            Assert.That(regular!.Access.Select(tag => tag.Id), Does.Not.Contain("Chemistry"));
            jobs.ExtendedAccess = true;
            var extended = editor.InspectPdaCard(target, "MedicalIDCard", worn: false);
            Assert.That(extended!.Access.Select(tag => tag.Id), Does.Contain("Chemistry"));
            editor.Close();
        });
        await RunTicks(15);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task OutfitPresetEditsDefaultRoleLoadoutPda(bool autoName)
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var editor = OpenEditor(net, promote: true);
            // DoctorGear supplies the headset only. The standard role loadout supplies the uniform and PDA.
            var draftName = autoName ? new string('A', 512) + "\n" : new string(' ', 100) + "Testing Doctor";
            var cardDraft = new OutfitPdaCard("MedicalPDA", null, draftName,
                "Specialist", null, ["Chemistry"], UseCharacterName: autoName);
            editor.HandleMessage(new OutfitEditorMessage.Preset("DoctorGear", false, [], cardDraft));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(target, "id", out var item), Is.True);
            var pda = SEntMan.GetComponent<PdaComponent>(item!.Value);
            Assert.That(SEntMan.System<IdCardSystem>().TryGetIdCard(item.Value, out var actual), Is.True);
            var expectedName = autoName ? SEntMan.GetComponent<MetaDataComponent>(target).EntityName : "Testing Doctor";
            Assert.That(actual.Comp.FullName, Is.EqualTo(expectedName));
            Assert.That(pda.OwnerName, Is.EqualTo(actual.Comp.FullName));
            Assert.That(actual.Comp.LocalizedJobTitle, Is.EqualTo("Specialist"));
            Assert.That(SEntMan.System<SharedUserInterfaceSystem>()
                .TryGetUiState<PdaUpdateState>(item.Value, PdaUiKey.Key, out var state), Is.True);
            Assert.That(state!.PdaOwnerInfo.IdOwner, Is.EqualTo(actual.Comp.FullName));
            Assert.That(state.PdaOwnerInfo.ActualOwnerName, Is.EqualTo(actual.Comp.FullName));
            Assert.That(state.PdaOwnerInfo.JobTitle, Is.EqualTo("Specialist"));
            Assert.That(SEntMan.System<AccessSystem>().TryGetTags(actual.Owner)!.Select(tag => tag.Id),
                Does.Contain("Chemistry"));
        });
        await RunTicks(15);
    }
}
