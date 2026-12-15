using System.Linq;
using Content.Arcane.Shared.EvidenceHandling;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Forensics;
using Content.Shared.Forensics.Components;
using Content.Shared.Item;
using Content.Shared.Labels.EntitySystems;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Paper;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class EvidenceHandlingTest : InteractionTest
{
    private const string Bag = "ArcaneEvidenceBag";
    private const string Slot = ArcaneEvidenceBagComponent.EvidenceSlot;
    private const string TargetPrint = "training-item-print";
    private static readonly ProtoId<LatheRecipePackPrototype> SecurityEquipment = "SecurityEquipmentStatic";
    private const string BagPrint = "training-bag-print";

    private static readonly ProtoId<RoleLoadoutPrototype> Detective = "JobDetective";
    private static readonly ProtoId<LoadoutGroupPrototype> DetectiveEquipment = "ArcaneDetectiveEquipment";
    private static readonly ProtoId<LoadoutPrototype> ExtraCamera = "ArcaneDetectiveTravelCamera";

    [Test]
    public async Task ExtraCameraIsAnOptionalDetectiveBackpackLoadout()
    {
        await Server.WaitAssertion(() =>
        {
            var role = ProtoMan.Index(Detective);
            var choice = ProtoMan.Index(DetectiveEquipment);
            var camera = ProtoMan.Index(ExtraCamera);
            Assert.That(role.Groups, Does.Contain(DetectiveEquipment));
            Assert.That(role.Groups.Any(group => group.Id == "DetectiveJobTrinkets"), Is.True);
            Assert.That(choice.MinLimit, Is.Zero);
            Assert.That(choice.DefaultSelected, Is.Zero);
            Assert.That(choice.Loadouts, Is.EqualTo(new[] { ExtraCamera }));
            Assert.That(camera.Equipment, Is.Empty);
            Assert.That(camera.Storage.Single().Key.Id, Is.EqualTo("back"));
            Assert.That(camera.Storage.Single().Value.Select(id => id.Id), Is.EqualTo(new[] { "TravelCamera" }));
        });
    }

    [Test]
    public async Task OriginalScansThroughSealAndReturnsWithLabel()
    {
        var bag = ToServer(await SpawnTarget(Bag));
        var item = ToServer(await PlaceInHands("Wrench"));
        var slots = SEntMan.System<ItemSlotsSystem>();
        var paper = EntityUid.Invalid;

        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<ForensicsComponent>(item).Fingerprints.Add(TargetPrint);
            SEntMan.EnsureComponent<ForensicsComponent>(bag).Fingerprints.Add(BagPrint);
        });
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(slots.GetItemOrNull(bag, Slot), Is.EqualTo(item));
            Assert.That(slots.TryGetSlot(bag, Slot, out var slot), Is.True);
            Assert.That(slot!.Locked, Is.True);
            Assert.That(slots.TryEject(bag, Slot, SPlayer, out _), Is.False);
            Assert.That(SEntMan.System<SharedContainerSystem>().CanRemove(item, slot.ContainerSlot!), Is.False);
            Assert.That(SEntMan.GetComponent<ItemComponent>(bag).Size, Is.EqualTo(SEntMan.GetComponent<ItemComponent>(item).Size));
        });

        await Server.WaitPost(() =>
        {
            paper = SEntMan.SpawnAtPosition("Paper", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(HandSys.TryPickup(SPlayer, paper, Hands!.ActiveHandId!, false, false, false, Hands), Is.True);
            SEntMan.System<PaperSystem>().SetContent(paper, "Evidence A-7");
        });
        await Pair.RunUntilSynced();
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<LabelSystem>().TryGetLabel<PaperComponent>(bag, out var label), Is.True);
            Assert.That(label!.Value.Owner, Is.EqualTo(paper));
            Assert.That(slots.GetItemOrNull(bag, Slot), Is.EqualTo(item));
        });

        var scannerNet = await PlaceInHands("ForensicScanner");
        var scanner = ToServer(scannerNet);
        await Interact();

        await Server.WaitAssertion(() =>
        {
            var data = SEntMan.GetComponent<ForensicScannerComponent>(scanner);
            Assert.That(data.Fingerprints, Does.Contain(TargetPrint));
            Assert.That(data.Fingerprints, Does.Not.Contain(BagPrint));
            Assert.That(data.ScanTime, Is.Not.Null);
            Assert.That(data.LastScannedName, Is.EqualTo(SEntMan.GetComponent<MetaDataComponent>(item).EntityName));
            Assert.That(slots.GetItemOrNull(bag, Slot), Is.EqualTo(item));
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.GetComponent<ForensicScannerComponent>(CEntMan.GetEntity(scannerNet)).ScanTime, Is.Not.Null);
        });

        await SendBui(ForensicScannerUiKey.Key, new ForensicScannerPrintMessage(), scannerNet);
        await Server.WaitAssertion(() =>
        {
            var reports = SEntMan.EntityQuery<PaperComponent, MetaDataComponent>()
                .Where(e => e.Item2.EntityPrototype?.ID == "ForensicReportPaper")
                .Select(e => e.Item1.Content).ToArray();
            Assert.That(reports, Has.Length.EqualTo(1));
            Assert.That(reports[0], Does.Contain(TargetPrint));
            Assert.That(reports[0], Does.Not.Contain(BagPrint));
            Assert.That(reports[0], Does.Match(@"\d{2}:\d{2}:\d{2}"));
        });
        await CloseBui(ForensicScannerUiKey.Key, scannerNet);

        await Pickup(Target);
        await UseInHand();
        await RunTicks(15);
        await CancelDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(bag), Is.True);
            Assert.That(slots.GetItemOrNull(bag, Slot), Is.EqualTo(item));
        });

        await UseInHand();
        await RunTicks(15);
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(bag), Is.False);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(SEntMan.EntityExists(item), Is.True);
            Assert.That(SEntMan.EntityExists(paper), Is.True);
            Assert.That(containers.TryGetContainingContainer(item, out _), Is.False);
            Assert.That(containers.TryGetContainingContainer(paper, out _), Is.False);
            Assert.That(SEntMan.GetComponent<PaperComponent>(paper).Content, Is.EqualTo("Evidence A-7"));
        });
    }

    [Test]
    public async Task BagRejectsOversizeAndOtherContainersAndFitsLargeEvidenceInCabinet()
    {
        var bag = ToServer(await SpawnTarget(Bag));
        var item = ToServer(await PlaceInHands("Wrench"));
        var slots = SEntMan.System<ItemSlotsSystem>();
        var items = SEntMan.System<SharedItemSystem>();

        await Server.WaitPost(() => items.SetSize(item, "Huge"));
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(slots.GetItemOrNull(bag, Slot), Is.Null);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(item));
        });

        await Server.WaitPost(() => items.SetSize(item, "Large"));
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(slots.GetItemOrNull(bag, Slot), Is.EqualTo(item));
            Assert.That(SEntMan.GetComponent<ItemComponent>(bag).Size.Id, Is.EqualTo("Large"));
            var cabinet = SEntMan.SpawnAtPosition("filingCabinetDrawer", SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(SEntMan.System<SharedStorageSystem>().CanInsert(cabinet, bag, out _), Is.True);
        });

        var empty = ToServer(await SpawnTarget(Bag));
        var another = ToServer(await PlaceInHands(Bag));
        await Interact();
        await Server.WaitAssertion(() =>
        {
            Assert.That(slots.GetItemOrNull(empty, Slot), Is.Null);
            Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(another));
        });
    }

    [Test]
    public async Task DetectiveKitRecorderAndRoundStartRecipeMatchTheirPrototypes()
    {
        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var caseId = SEntMan.SpawnAtPosition("ArcaneBriefcaseDetective", coords);
            var storage = SEntMan.GetComponent<StorageComponent>(caseId);
            var contents = storage.Container.ContainedEntities.ToDictionary(i =>
                SEntMan.GetComponent<MetaDataComponent>(i).EntityPrototype!.ID);
            Assert.That(contents.Keys, Is.EquivalentTo(new[]
            {
                "ArcaneBoxEvidenceBag", "BoxEvidenceMarkers", "BoxForensicPad", "BloodTrak",
                "ForensicScanner", "HandLabeler", "TravelCamera", "HoloprojectorSecurity",
            }));
            Assert.That(SEntMan.GetComponent<StorageComponent>(contents["ArcaneBoxEvidenceBag"])
                .Container.ContainedEntities, Has.Count.EqualTo(5));

            var recorderBox = SEntMan.SpawnAtPosition("BoxTapeRecorder", coords);
            var tapes = SEntMan.GetComponent<StorageComponent>(recorderBox).Container.ContainedEntities
                .Select(i => SEntMan.GetComponent<MetaDataComponent>(i).EntityPrototype!.ID).ToArray();
            Assert.That(tapes, Is.EquivalentTo(new[] { "TapeRecorder", "CassetteTape", "CassetteTape", "CassetteTape", "CassetteTape" }));

            var containers = SEntMan.System<SharedContainerSystem>();
            foreach (var (source, supplied) in new[]
                     {
                         ("LockerDetectiveFilled", "ArcaneBriefcaseDetective"),
                         ("CrateSecuritySupplies", "ArcaneBoxEvidenceBag"),
                     })
            {
                var spawned = SEntMan.SpawnAtPosition(source, coords);
                Assert.That(containers.TryGetContainer(spawned, "entity_storage", out var inventory), Is.True);
                Assert.That(inventory!.ContainedEntities.Select(i =>
                    SEntMan.GetComponent<MetaDataComponent>(i).EntityPrototype!.ID), Does.Contain(supplied));
            }

            var staticRecipes = ProtoMan.Index(SecurityEquipment);
            Assert.That(staticRecipes.Recipes.Select(r => r.Id), Does.Contain(Bag));
        });
    }
}
