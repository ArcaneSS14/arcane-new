using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Construction.Components;
using Content.Shared.Containers.ItemSlots;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ContrabandBoardFlatpackTest : InteractionTest
{
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task DetectorBoardPassesTheSlotPacksAndUnpacksThroughNormalInteractions()
    {
        var machineNet = await SpawnTarget("MachineFlatpacker");
        var machine = SEntMan.GetEntity(machineNet);
        var apc = await SpawnEntity("APCBasic", SEntMan.GetCoordinates(TargetCoords));
        await RunTicks(5);
        var boardNet = await PlaceInHands("ContrabandDetectorCircuitboard");
        var board = SEntMan.GetEntity(boardNet);
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<ItemSlotsSystem>().TryGetSlot(machine, "board_slot", out var slot), Is.True);
            Assert.That(slot!.Item, Is.EqualTo(board));
        });
        await InteractUsing("SheetSteel", 10);
        await InteractUsing("SheetGlass", 10);
        await Activate();
        Assert.That(IsUiOpen(FlatpackCreatorUIKey.Key), Is.True);
        await SendBui(FlatpackCreatorUIKey.Key, new FlatpackCreatorStartPackBuiMessage());
        await RunTicks(250);
        NetEntity flatpack = default;
        EntityUid flatpackUid = default;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(board), Is.False);
            var packed = SEntMan.AllEntities<FlatpackComponent>().Single(e => e.Comp.Entity == "ContrabandDetector");
            flatpackUid = packed;
            flatpack = SEntMan.GetNetEntity(packed);
            SEntMan.DeleteEntity(machine);
            SEntMan.DeleteEntity(apc);
        });
        await RunTicks(5);
        await PlaceInHands("Multitool");
        await Interact(flatpack, TargetCoords);
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(flatpackUid), Is.False);
            Assert.That(SEntMan.AllEntities<MetaDataComponent>()
                .Any(e => e.Comp.EntityPrototype?.ID == "ContrabandDetector"), Is.True);
        });
    }
}
