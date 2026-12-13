#nullable enable
using System.Linq;
using Content.Arcane.Server.Silicons.Boris;
using Content.Arcane.Shared.Silicons.Boris;
using Content.Goobstation.Shared.CustomLawboard;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Station.Systems;
using Content.Shared.Actions;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Lock;
using Content.Shared.Mind;
using Content.Shared.Radio.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Components;
using Content.Shared.Wires;
using Content.Trauma.Common.Silicons.Borgs;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class P27RoboticsRuntimeTest : InteractionTest
{
    private EntityCoordinates Center => MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));

    [Test]
    public async Task BorisListsNewChassisAndPreservesSelectedChannelsOnBoardRemoval()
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
            var borg = SEntMan.SpawnAttachedTo("BorgChassisSelectable", Center);
            var battery = SEntMan.SpawnAttachedTo("PowerCellHigh", Center);
            var panel = SEntMan.GetComponent<WiresPanelComponent>(borg);
            SEntMan.System<LockSystem>().Unlock(borg, null);
            Assert.That(SEntMan.System<SharedWiresSystem>().TogglePanel(borg, panel, true), Is.True);

            var board = SEntMan.SpawnAttachedTo("AiRemoteBrain", Center);
            var install = new BorgChassisInteractAfterEvent(borg, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(board, ref install);
            Assert.That(install.Handled, Is.True);
            var tracker = SEntMan.AddComponent<StationTrackerComponent>(borg);
            stations.SetStation((borg, tracker), station);
            var boris = SEntMan.System<BorisSystem>();
            Assert.That(boris.TryControl(brain, borg), Is.False, "An empty cell slot must still prevent control.");
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(borg, "cell_slot", battery, user: null), Is.True);
            stations.SetStation((borg, tracker), otherStation);
            Assert.That(boris.TryControl(brain, borg), Is.False);
            stations.SetStation((borg, tracker), station);

            var otherMind = minds.CreateMind(null, "Boris test occupant");
            minds.TransferTo(otherMind, borg);
            Assert.That(boris.TryControl(brain, borg), Is.False);
            Assert.That(minds.TryGetMind(borg, out var occupant, out _) && occupant == otherMind.Owner, Is.True);
            minds.TransferTo(otherMind, null, createGhost: false);

            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            Assert.That(ui.TryOpenUi(brain, BorisUiKey.Devices, brain), Is.True);
            Assert.That(ui.TryGetUiState<BorisDeviceState>(brain, BorisUiKey.Devices, out var devices), Is.True);
            Assert.That(devices!.Devices.Select(device => device.Target), Is.EquivalentTo(new[] { SEntMan.GetNetEntity(borg) }));

            var radio = SEntMan.GetComponent<ActiveRadioComponent>(borg);
            var transmitter = SEntMan.GetComponent<IntrinsicRadioTransmitterComponent>(borg);
            Assert.That(boris.TryControl(brain, borg), Is.True);
            Assert.That(minds.TryGetMind(borg, out var controlled, out _) && controlled == aiMind.Owner, Is.True);
            Assert.That(minds.TryGetMind(brain, out _, out _), Is.False);
            var typeUi = BorgSwitchableTypeUiKey.SelectBorgType;
            Assert.That(ui.TryOpenUi(borg, typeUi, borg), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(borg, new BorgSelectTypeMessage("engineering", "engineer_default")
            {
                Actor = borg,
                UiKey = typeUi,
            });
            Assert.That(SEntMan.GetComponent<BorgSwitchableTypeComponent>(borg).SelectedBorgType?.Id, Is.EqualTo("engineering"));
            Assert.That(radio.Channels.Any(channel => channel.Id == "Command"), Is.True);
            Assert.That(transmitter.Channels.Any(channel => channel.Id == "Command"), Is.True);

            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainingContainer(board, out var slot), Is.True);
            Assert.That(containers.Remove(board, slot!), Is.True);
            Assert.That(minds.TryGetMind(brain, out var returned, out _) && returned == aiMind.Owner, Is.True);
            Assert.That(minds.TryGetMind(borg, out _, out _), Is.False);
            Assert.That(radio.Channels.Select(channel => channel.Id), Is.EquivalentTo(new[] { "Common", "Binary", "Engineering" }));
            Assert.That(transmitter.Channels.Select(channel => channel.Id), Is.EquivalentTo(new[] { "Common", "Binary", "Engineering" }));
            Assert.That(SEntMan.GetComponent<StationAiCoreComponent>(core).Remote, Is.True);
        });
    }
}
