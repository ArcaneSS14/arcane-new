using System.Collections.Generic;
using Content.Server.DeviceNetwork.Systems;
using Content.Shared.DeviceNetwork.Components;
using Robust.Shared.EntitySerialization;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.IntegrationTests.Tests.DeviceNetwork;

public sealed partial class DeviceNetworkTest
{
    [Test]
    public async Task TechleadSerializedForwardListIsUnlinkedWhenDeviceDisappears()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var device = SSpawnAtPosition("DummyNetworkDevice", map.GridCoords);
            var list = SSpawnAtPosition(null, map.GridCoords);
            // A loaded map provides Devices before the component starts, without DeviceLists.
            var reader = new EntityDeserializer(SEntMan.EntitySysManager.DependencyCollection,
                new MappingDataNode(), DeserializationOptions.Default);
            reader.UidMap.Add(1, device);
            var data = new MappingDataNode();
            data.Add("devices", new SequenceDataNode(new ValueDataNode("1")));
            var comp = Server.ResolveDependency<ISerializationManager>().Read<DeviceListComponent>(data, reader);
            SEntMan.AddComponent(list, comp);
            Assert.That(SComp<DeviceNetworkComponent>(device).DeviceLists, Does.Contain(list));
            Server.System<DeviceListSystem>().VerifyDeviceList(list);

            var secondList = SSpawnAtPosition(null, map.GridCoords);
            SEntMan.AddComponent(secondList, new DeviceListComponent());
            Server.System<DeviceListSystem>().UpdateDeviceList(secondList, new List<EntityUid> { device });
            SEntMan.DeleteEntity(device);
            Assert.That(comp.Devices, Is.Empty);
            Assert.That(SComp<DeviceListComponent>(secondList).Devices, Is.Empty);
            Server.System<DeviceListSystem>().VerifyDeviceList(list);
            Server.System<DeviceListSystem>().VerifyDeviceList(secondList);
        });
    }
}
