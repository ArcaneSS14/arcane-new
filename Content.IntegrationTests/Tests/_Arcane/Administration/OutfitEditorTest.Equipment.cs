using System.Linq;
using Content.Server.Access.Systems;
using Content.Server.Administration.UI;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Robust.Shared.Containers;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class OutfitEditorTest
{
    private const string GrayUniform = "ClothingUniformJumpsuitColorGrey";
    private const string BlueUniform = "ClothingUniformJumpsuitColorBlue";

    [Test]
    public async Task ReplacingUniformKeepsAndEditsTheSamePdaCard()
    {
        const string pdaPrototype = "PassengerPDA";
        var net = await Spawn("MobHuman", PlayerCoords);
        EntityUid originalUniform = default;
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            originalUniform = EquipForOutfitTest(target, "jumpsuit", GrayUniform);
            var pda = EquipForOutfitTest(target, "id", pdaPrototype);
            var pocket = EquipForOutfitTest(target, "pocket1", "Pen");
            var cards = SEntMan.System<IdCardSystem>();
            Assert.That(cards.TryGetIdCard(pda, out var originalCard), Is.True);

            var editor = OpenEditor(net, promote: true);
            var edit = new OutfitPdaCard(pdaPrototype, SEntMan.GetNetEntity(originalCard.Owner),
                "Reassigned passenger", "Passenger", null, []);
            editor.HandleMessage(new OutfitEditorMessage.Custom([new("jumpsuit", BlueUniform, false)], edit));

            Assert.That(editor.IsShutDown, Is.True);
            AssertDroppedNextTo(originalUniform, target);
            Assert.That(inventory.TryGetSlotEntity(target, "id", out var keptPda), Is.True);
            Assert.That(keptPda, Is.EqualTo(pda));
            Assert.That(inventory.TryGetSlotEntity(target, "pocket1", out var keptPocket), Is.True);
            Assert.That(keptPocket, Is.EqualTo(pocket));
            Assert.That(cards.TryGetIdCard(pda, out var keptCard), Is.True);
            Assert.That(keptCard.Owner, Is.EqualTo(originalCard.Owner));
            Assert.That(keptCard.Comp.FullName, Is.EqualTo("Reassigned passenger"));
        });
        await RunTicks(15);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(originalUniform), Is.True,
            "The replaced uniform must survive as a loose item."));
    }

    [Test]
    public async Task CaptainPresetDoesNotSpawnOverriddenPdaAndDropsPreviousEquipmentIntact()
    {
        const string defaultPda = "CaptainPDA";
        const string selectedPda = "PassengerPDA";
        var net = await Spawn("MobHuman", PlayerCoords);
        EntityUid previousPda = default, previousCard = default, previousHeldItem = default;
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            EquipForOutfitTest(target, "jumpsuit", GrayUniform);
            previousPda = EquipForOutfitTest(target, "id", "ClownPDA");
            var cards = SEntMan.System<IdCardSystem>();
            Assert.That(cards.TryGetIdCard(previousPda, out var originalCard), Is.True);
            previousCard = originalCard.Owner;
            var hands = SEntMan.System<SharedHandsSystem>();
            var hand = hands.EnumerateHands(target).First();
            previousHeldItem = SEntMan.SpawnAtPosition(Hat, SEntMan.GetComponent<TransformComponent>(target).Coordinates);
            Assert.That(hands.TryPickup(target, previousHeldItem, hand, checkActionBlocker: false, animate: false), Is.True);

            var defaultPdasSpawned = 0;
            void CountDefaultPda(Entity<MetaDataComponent> entity)
            {
                if (entity.Comp.EntityPrototype?.ID == defaultPda)
                    defaultPdasSpawned++;
            }

            var editor = OpenEditor(net, promote: true);
            SEntMan.EntityInitialized += CountDefaultPda;
            try
            {
                editor.HandleMessage(new OutfitEditorMessage.Preset("CaptainGear", false,
                    [new("id", selectedPda, false), new(hand, "Pen", true)]));
            }
            finally
            {
                SEntMan.EntityInitialized -= CountDefaultPda;
            }

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(defaultPdasSpawned, Is.Zero, "A superseded preset PDA should never be spawned.");
            AssertDroppedNextTo(previousPda, target);
            AssertDroppedNextTo(previousHeldItem, target);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(target, "id", out var pda), Is.True);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(pda!.Value).EntityPrototype!.ID, Is.EqualTo(selectedPda));
            Assert.That(hands.GetHeldItem(target, hand), Is.Not.Null);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(hands.GetHeldItem(target, hand)!.Value).EntityPrototype!.ID,
                Is.EqualTo("Pen"));
        });
        await RunTicks(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(previousPda), Is.True);
            Assert.That(SEntMan.EntityExists(previousHeldItem), Is.True);
            Assert.That(SEntMan.System<IdCardSystem>().TryGetIdCard(previousPda, out var keptCard), Is.True);
            Assert.That(keptCard.Owner, Is.EqualTo(previousCard), "The dropped PDA keeps its original ID card.");
        });
    }

    [Test]
    public async Task MissingDependencyRejectsTheWholeOutfitBeforeChangingOtherSlots()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            var oldShoes = EquipForOutfitTest(target, "shoes", "ClothingShoesColorWhite");
            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Custom(
                [new("shoes", Shoes, false), new("id", "PassengerPDA", false)],
                effects: [new(OutfitJobEffectKind.Implant, "MindShieldImplant")]));

            Assert.That(editor.IsShutDown, Is.False);
            Assert.That(inventory.TryGetSlotEntity(target, "shoes", out var keptShoes), Is.True);
            Assert.That(keptShoes, Is.EqualTo(oldShoes));
            Assert.That(inventory.TryGetSlotEntity(target, "id", out _), Is.False);
            Assert.That(SEntMan.TryGetComponent<ImplantedComponent>(target, out var implants) &&
                        implants.ImplantContainer.ContainedEntities.Any(), Is.False);
            editor.Close();
        });
        await RunTicks(15);
    }

    [Test]
    public async Task LiveSlotBlockLeavesTheExistingOutfitUntouched()
    {
        const string socksPrototype = "ClothingSocksBee";
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            var oldUniform = EquipForOutfitTest(target, "jumpsuit", GrayUniform);
            var shoes = EquipForOutfitTest(target, "shoes", Shoes);
            var socks = SEntMan.SpawnAtPosition(socksPrototype, SEntMan.GetComponent<TransformComponent>(target).Coordinates);
            try
            {
                Assert.That(inventory.CanEquip(target, socks, "socks", out _, assumeEmpty: true), Is.False,
                    "The fixture's worn shoes must trigger live slot blocking.");
            }
            finally
            {
                SEntMan.DeleteEntity(socks);
            }

            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Custom(
                [new("jumpsuit", BlueUniform, false), new("socks", socksPrototype, false)]));

            Assert.That(editor.IsShutDown, Is.False);
            Assert.That(inventory.TryGetSlotEntity(target, "jumpsuit", out var keptUniform), Is.True);
            Assert.That(keptUniform, Is.EqualTo(oldUniform));
            Assert.That(inventory.TryGetSlotEntity(target, "shoes", out var keptShoes), Is.True);
            Assert.That(keptShoes, Is.EqualTo(shoes));
            Assert.That(inventory.TryGetSlotEntity(target, "socks", out _), Is.False);
            editor.Close();
        });
        await RunTicks(15);
    }

    [Test]
    public async Task ReplacingOuterArmorPreservesCompatibleSuitStorage()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            EquipForOutfitTest(target, "outerClothing", "ClothingOuterArmorBasic");
            var tank = EquipForOutfitTest(target, "suitstorage", "OxygenTankFilled");

            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Custom(
                [new("outerClothing", "ClothingOuterArmorBasicSlim", false)]));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(inventory.TryGetSlotEntity(target, "suitstorage", out var keptTank), Is.True);
            Assert.That(keptTank, Is.EqualTo(tank));
        });
        await RunTicks(15);
    }

    [Test]
    public async Task EditorClosesWhenTargetDisappearsBeforeOpen()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        SetOutfitEui editor = null!;
        await Server.WaitAssertion(() =>
        {
            SEntMan.DeleteEntity(SEntMan.GetEntity(net));
            editor = OpenEditor(net, promote: true);
        });
        await RunTicks(15);
        await Server.WaitAssertion(() => Assert.That(editor.IsShutDown, Is.True));
    }

    private void AssertDroppedNextTo(EntityUid item, EntityUid target)
    {
        Assert.That(SEntMan.EntityExists(item), Is.True);
        Assert.That(SEntMan.System<SharedContainerSystem>().IsEntityInContainer(item), Is.False);
        var transform = SEntMan.System<SharedTransformSystem>();
        Assert.That(transform.GetWorldPosition(item), Is.EqualTo(transform.GetWorldPosition(target)));
    }

    private EntityUid EquipForOutfitTest(EntityUid target, string slot, string prototype)
    {
        var item = SEntMan.SpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(target).Coordinates);
        Assert.That(SEntMan.System<InventorySystem>().TryEquip(target, item, slot, silent: true, force: true), Is.True);
        return item;
    }
}
