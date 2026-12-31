using Content.Arcane.Server.EntityCloner;
using Content.Arcane.Server.PdaMessenger;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Tests.DeviceNetwork;
using Content.Server.DeviceNetwork.Systems;
using Content.Shared.DeviceNetwork.Components;
using Content.Shared.Interaction;
using Content.Shared.NameIdentifier;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Container = Robust.Shared.Containers.Container;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class EntityClonerTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  name: TestEntityClonerNetworkDevice
  id: TestEntityClonerNetworkDevice
  components:
  - type: DeviceNetwork
    transmitFrequency: 100
    receiveFrequency: 100
  - type: NameIdentifier
    group: CargoTelepads
  - type: PdaMessengerId

- type: entity
  parent: BaseItem
  id: TestEntityClonerHolder
";

    [Test]
    public async Task ClonedEntityDoesNotUnregisterOriginalRegistrations()
    {
        await Pair.CreateTestMap();
        var server = Pair.Server;
        EntityUid original = default;
        EntityUid sender = default;
        EntityClonerSystem cloner = default!;
        DeviceNetworkSystem deviceNet = default!;
        DeviceNetworkTestSystem probe = default!;

        await server.WaitAssertion(() =>
        {
            cloner = SEntMan.System<EntityClonerSystem>();
            deviceNet = SEntMan.System<DeviceNetworkSystem>();
            probe = SEntMan.System<DeviceNetworkTestSystem>();
            original = SSpawnAtPosition("TestEntityClonerNetworkDevice", TestMap!.GridCoords);
            sender = SSpawnAtPosition("TestEntityClonerNetworkDevice", TestMap.GridCoords);
        });

        EntityUid clone = default;
        var originalAddress = string.Empty;
        var cloneAddress = string.Empty;
        var originalNameId = -1;
        var originalMessengerId = string.Empty;

        await server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.TryGetComponent<DeviceNetworkComponent>(original, out var originalDevice), Is.True);
            Assert.That(SEntMan.TryGetComponent<NameIdentifierComponent>(original, out var originalName), Is.True);
            Assert.That(SEntMan.TryGetComponent<PdaMessengerIdComponent>(original, out var originalMessenger), Is.True);
            Assert.That(originalDevice!.Address, Is.Not.Empty);
            Assert.That(originalName!.Identifier, Is.Not.EqualTo(-1));
            Assert.That(originalMessenger!.UserId, Is.Not.Null);
            Assert.That(deviceNet.IsDeviceConnected((original, originalDevice)), Is.True);

            originalAddress = originalDevice.Address;
            originalNameId = originalName.Identifier;
            originalMessengerId = originalMessenger.UserId!;

            Assert.That(cloner.TryClone(original, out clone), Is.True);
            Assert.That(SEntMan.TryGetComponent<DeviceNetworkComponent>(clone, out var cloneDevice), Is.True);
            Assert.That(SEntMan.TryGetComponent<NameIdentifierComponent>(clone, out var cloneName), Is.True);
            Assert.That(SEntMan.TryGetComponent<PdaMessengerIdComponent>(clone, out var cloneMessenger), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(cloneDevice!.Address, Is.Not.Empty);
                Assert.That(cloneDevice.Address, Is.Not.EqualTo(originalAddress));
                Assert.That(deviceNet.IsDeviceConnected((clone, cloneDevice)), Is.True);
                Assert.That(deviceNet.IsDeviceConnected((original, originalDevice)), Is.True);
                Assert.That(cloneName!.Identifier, Is.Not.EqualTo(-1));
                Assert.That(cloneName.Identifier, Is.Not.EqualTo(originalNameId));
                Assert.That(cloneMessenger!.UserId, Is.Not.Null);
                Assert.That(cloneMessenger.UserId, Is.Not.EqualTo(originalMessengerId));
            });

            cloneAddress = cloneDevice.Address;
        });

        await server.WaitAssertion(() => SEntMan.DeleteEntity(clone));

        await server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(clone), Is.True);
            Assert.That(SEntMan.TryGetComponent<DeviceNetworkComponent>(original, out var originalDevice), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(deviceNet.IsDeviceConnected((original, originalDevice)), Is.True);
                Assert.That(deviceNet.IsAddressPresent(originalDevice!.DeviceNetId, originalAddress), Is.True);
                Assert.That(deviceNet.IsAddressPresent(originalDevice.DeviceNetId, cloneAddress), Is.False);
            });

            var payload = new TestPayload("still registered", 1, true);
            deviceNet.SendPacket(sender, originalAddress, ref payload, 100);
            Assert.That(probe.LastPayload, Is.EqualTo(payload));
        });
    }

    [Test]
    public async Task ClonedConfiguratorRebuildsSavedDeviceKeys()
    {
        await Pair.CreateTestMap();
        var server = Pair.Server;
        EntityUid holder = default;
        EntityUid originalConfigurator = default;
        EntityUid originalDevice = default;
        EntityUid clone = default;
        EntityClonerSystem cloner = default!;
        NetworkConfiguratorSystem configurators = default!;
        EntityUid user = default;

        await server.WaitAssertion(() =>
        {
            cloner = SEntMan.System<EntityClonerSystem>();
            configurators = SEntMan.System<NetworkConfiguratorSystem>();
            var containers = SEntMan.System<SharedContainerSystem>();
            user = SSpawnAtPosition("TestEntityClonerHolder", TestMap!.GridCoords);
            Assert.That(user.IsValid(), Is.True);

            holder = SSpawnAtPosition("TestEntityClonerHolder", TestMap.GridCoords);
            originalDevice = SSpawnAtPosition("TestEntityClonerNetworkDevice", TestMap.GridCoords);
            originalConfigurator = SSpawnAtPosition("Multitool", TestMap.GridCoords);

            var container = containers.EnsureContainer<Container>(holder, "items");
            Assert.That(containers.Insert(originalDevice, container), Is.True);
            Assert.That(containers.Insert(originalConfigurator, container), Is.True);

            SEntMan.EventBus.RaiseLocalEvent(originalConfigurator,
                new AfterInteractEvent(user, originalConfigurator, originalDevice,
                    SEntMan.GetComponent<TransformComponent>(originalDevice).Coordinates, true));

            var originalAddress = SEntMan.GetComponent<DeviceNetworkComponent>(originalDevice).Address;
            Assert.That(originalAddress, Is.Not.Empty);

            var originalConfig = SEntMan.GetComponent<NetworkConfiguratorComponent>(originalConfigurator);
            var originalSaved = configurators.GetSavedDevices((originalConfigurator, originalConfig));
            Assert.That(originalSaved, Has.Count.EqualTo(1));
            Assert.That(originalSaved.ContainsKey(originalAddress), Is.True);

            Assert.That(cloner.TryClone(holder, out clone), Is.True);
        });

        EntityUid cloneConfigurator = default;
        EntityUid cloneDevice = default;

        await server.WaitAssertion(() =>
        {
            using var cloneChildren = SEntMan.GetComponent<TransformComponent>(clone).ChildEnumerator;
            while (cloneChildren.MoveNext(out var child))
            {
                if (SEntMan.HasComponent<NetworkConfiguratorComponent>(child))
                    cloneConfigurator = child;
                else if (SEntMan.HasComponent<DeviceNetworkComponent>(child))
                    cloneDevice = child;
            }

            Assert.That(cloneConfigurator.IsValid(), Is.True);
            Assert.That(cloneDevice.IsValid(), Is.True);

            var originalAddress = SEntMan.GetComponent<DeviceNetworkComponent>(originalDevice).Address;
            var cloneAddress = SEntMan.GetComponent<DeviceNetworkComponent>(cloneDevice).Address;
            var cloneConfig = SEntMan.GetComponent<NetworkConfiguratorComponent>(cloneConfigurator);
            var cloneSaved = configurators.GetSavedDevices((cloneConfigurator, cloneConfig));

            Assert.Multiple(() =>
            {
                Assert.That(cloneAddress, Is.Not.Empty);
                Assert.That(cloneAddress, Is.Not.EqualTo(originalAddress));
                Assert.That(cloneSaved, Has.Count.EqualTo(1));
                Assert.That(cloneSaved.ContainsKey(cloneAddress), Is.True);
                Assert.That(cloneSaved.ContainsKey(originalAddress), Is.False);
                Assert.That(cloneSaved[cloneAddress], Is.EqualTo(cloneDevice));
            });

            // Adding the original device to the cloned configurator must not collide with a stale key.
            SEntMan.EventBus.RaiseLocalEvent(cloneConfigurator,
                new AfterInteractEvent(user, cloneConfigurator, originalDevice,
                    SEntMan.GetComponent<TransformComponent>(originalDevice).Coordinates, true));

            var updatedSaved = configurators.GetSavedDevices((cloneConfigurator, cloneConfig));
            Assert.Multiple(() =>
            {
                Assert.That(updatedSaved, Has.Count.EqualTo(2));
                Assert.That(updatedSaved[cloneAddress], Is.EqualTo(cloneDevice));
                Assert.That(updatedSaved[originalAddress], Is.EqualTo(originalDevice));
            });
        });
    }
}
