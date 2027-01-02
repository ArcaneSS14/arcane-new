#nullable enable
using System.Linq;
using Content.Arcane.Client.Administration.DropPods;
using Content.Arcane.Server.Administration.DropPods;
using Content.Arcane.Shared.Administration.DropPods;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Managers;
using Robust.Client.Placement;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.Controllers.Implementations;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using ClientDropPodSpawnSystem = Content.Arcane.Client.Administration.DropPods.AdminDropPodSpawnSystem;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed class AdminDropPodSpawnTest : InteractionTest
{
    private const string Payload = "AdminDropPodTestPayload";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: Paper
  id: AdminDropPodTestPayload
";

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true, DummyTicker = false };

    [Test]
    public async Task AdminOnlyDeliverySpawnsOnceAndDeletedMarkersDoNotDeliver()
    {
        await Server.WaitAssertion(() =>
        {
            var admins = Server.ResolveDependency<IAdminManager>();
            if (admins.GetAdminData(ServerSession!)?.CanAdminPlace() == true)
                admins.DeAdmin(ServerSession!);
            Assert.That(admins.GetAdminData(ServerSession!)?.CanAdminPlace() == true, Is.False);
        });

        // A forged message from an ordinary player still reaches the authoritative permission check.
        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new AdminDropPodSpawnRequestEvent(Payload, TargetCoords, Direction.East)));
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<AdminDropPodDeliveryComponent>(true).Count(), Is.Zero);
            Assert.That(PayloadCount(), Is.Zero);
            var admins = Server.ResolveDependency<IAdminManager>();
            admins.PromoteHost(ServerSession!);
            if (admins.GetAdminData(ServerSession!, includeDeAdmin: true)?.CanAdminPlace() == false)
                admins.ReAdmin(ServerSession!);
        });
        await RunTicks(5);
        await Server.WaitAssertion(() => Assert.That(
            Server.ResolveDependency<IAdminManager>().GetAdminData(ServerSession!)?.CanAdminPlace(), Is.True));

        EntitySpawnWindow window = null!;
        EntitySpawnButton nativeButton = null!;
        OptionButton mode = null!;
        await Client.WaitAssertion(() =>
        {
            var controller = UiMan.GetUIController<EntitySpawningUIController>();
            controller.ToggleWindow();
            window = UiMan.GetFirstWindow<EntitySpawnWindow>();
            var layout = window.OverrideMenu.Parent!.Parent!;
            Assert.That(layout.Children.Count(child => child.Name == "AdminDropPodSpawnOptions"), Is.EqualTo(1));
            controller.CloseWindow();
            controller.ToggleWindow();
            var row = layout.Children.Single(child => child.Name == "AdminDropPodSpawnOptions");
            mode = row.Children.OfType<OptionButton>().Single();
            mode.Mode = BaseButton.ActionMode.Press;

            window.SearchBar.SetText(Payload, invokeEvent: true);
            nativeButton = window.PrototypeList.Children.OfType<EntitySpawnButton>().Single(button => button.PrototypeID == Payload);
            nativeButton.ActualButton.Mode = BaseButton.ActionMode.Press;
        });

        // Select the mode before choosing the entity: the native UI sends PlacementChanged before updating its selection.
        await PickMode(mode, 1);
        await ClickControl(nativeButton.ActualButton);
        await Client.WaitAssertion(() =>
        {
            UiMan.GetUIController<AdminDropPodSpawnUIController>().FrameUpdate(new FrameEventArgs(0));
            var placement = CEntMan.System<PlacementSystem>();
            Assert.That(window.SelectedPrototype?.ID, Is.EqualTo(Payload));
            Assert.That(placement.Hijack, Is.TypeOf<AdminDropPodPlacementHijack>());
            Assert.That(window.SelectedButton, Is.SameAs(nativeButton));
            Assert.That(window.ReplaceButton.Disabled && window.OverrideMenu.Disabled, Is.True);
            placement.Direction = Direction.East;
            Assert.That(placement.Hijack!.HijackPlacementRequest(CEntMan.GetCoordinates(TargetCoords)), Is.True);
        });

        await PickMode(mode, 0);
        await Client.WaitAssertion(() =>
        {
            var placement = CEntMan.System<PlacementSystem>();
            Assert.That(placement.Hijack, Is.Null);
            Assert.That(placement.CurrentPermission?.EntityType, Is.EqualTo(Payload));
            Assert.That(window.ReplaceButton.Disabled || window.OverrideMenu.Disabled, Is.False);
            UiMan.GetUIController<EntitySpawningUIController>().CloseWindow();
            Assert.That(placement.IsActive, Is.False);
            // The pooled UI manager drops its window registry during recycling, but the native controller retains its instance.
            window.Dispose();
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(PayloadCount(), Is.Zero);
            var marker = OnlyMarker();
            // Exercise the existing timed despawn system without waiting through a full visual animation.
            SEntMan.GetComponent<TimedDespawnComponent>(marker).Lifetime = 0;
        });
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<AdminDropPodDeliveryComponent>(true).Count(), Is.Zero);
            Assert.That(PayloadCount(), Is.EqualTo(1));
            var payload = SEntMan.EntityQuery<MetaDataComponent>(true)
                .Single(meta => meta.EntityPrototype?.ID == Payload);
            var xform = SEntMan.GetComponent<TransformComponent>(payload.Owner);
            Assert.That(xform.LocalRotation, Is.EqualTo(Direction.East.ToAngle()));
            Assert.That(Transform.ToMapCoordinates(xform.Coordinates).Position,
                Is.EqualTo(Transform.ToMapCoordinates(SEntMan.GetCoordinates(TargetCoords)).Position));
        });

        await Client.WaitPost(() => CEntMan.System<ClientDropPodSpawnSystem>()
            .RequestDelivery(Payload, CEntMan.GetCoordinates(TargetCoords), Direction.South));
        await RunTicks(5);
        await Server.WaitPost(() => SEntMan.DeleteEntity(OnlyMarker()));
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<AdminDropPodDeliveryComponent>(true).Count(), Is.Zero);
            Assert.That(PayloadCount(), Is.EqualTo(1));
        });
    }

    private async Task PickMode(OptionButton mode, int index)
    {
        await ClickControl(mode);
        Button option = null!;
        await Client.WaitAssertion(() =>
        {
            var list = mode.OptionsScroll.Children.OfType<BoxContainer>().Single().Children.OfType<BoxContainer>().Single();
            option = list.Children.OfType<Button>().ElementAt(index);
            option.Mode = BaseButton.ActionMode.Press;
        });
        await ClickControl(option);
    }

    private EntityUid OnlyMarker()
    {
        var markers = SEntMan.EntityQuery<AdminDropPodDeliveryComponent>(true).ToArray();
        Assert.That(markers, Has.Length.EqualTo(1));
        return markers[0].Owner;
    }

    private int PayloadCount() =>
        SEntMan.EntityQuery<MetaDataComponent>(true).Count(meta => meta.EntityPrototype?.ID == Payload);
}
