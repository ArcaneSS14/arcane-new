using System.Linq;
using Content.Arcane.Client.Administration.Outfits;
using Content.Server.Access.Systems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Administration;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;
using ServerSetOutfitEui = Content.Server.Administration.UI.SetOutfitEui;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class OutfitEditorTest
{
    private const string GrayUniform = "ClothingUniformJumpsuitColorGrey";
    private const string BlueUniform = "ClothingUniformJumpsuitColorBlue";
    private const string HardBlockingShoes = "OutfitEditorTestHardBlockingShoes";

    [TestPrototypes]
    private const string HardBlockingShoesPrototype = """
        - type: entity
          parent: ClothingShoesColorBlack
          id: OutfitEditorTestHardBlockingShoes
          components:
          - type: SlotBlock
            slots: SOCKS
            selfAccessibleSlots: NONE
        """;

    [Test]
    public async Task CaptainPresetDoesNotSpawnOverriddenPdaAndDropsPreviousEquipmentIntact()
    {
        const string defaultPda = "CaptainPDA";
        const string selectedPda = "PassengerPDA";
        var net = await Spawn("MobHuman", PlayerCoords);
        EntityUid previousUniform = default, previousPda = default, previousCard = default, previousHeldItem = default;
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            previousUniform = EquipForOutfitTest(target, "jumpsuit", GrayUniform);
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
            AssertDroppedNextTo(previousUniform, target);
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
            Assert.That(SEntMan.EntityExists(previousUniform), Is.True);
            Assert.That(SEntMan.EntityExists(previousPda), Is.True);
            Assert.That(SEntMan.EntityExists(previousHeldItem), Is.True);
            Assert.That(SEntMan.System<IdCardSystem>().TryGetIdCard(previousPda, out var keptCard), Is.True);
            Assert.That(keptCard.Owner, Is.EqualTo(previousCard), "The dropped PDA keeps its original ID card.");
        });
    }

    [Test]
    public async Task NinjaPresetUsesNaturalHandsWhenReplacingHarmpack()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var pack = EquipForOutfitTest(target, "back", "ClothingBackpackHarmpack");
            var equipmentHands = SEntMan.System<ExtraHandsEquipmentSystem>().GetEquipmentHandIds(target);
            var hands = SEntMan.System<SharedHandsSystem>();
            var extraHand = equipmentHands.First();
            Assert.That(hands.TrySetActiveHand(target, extraHand), Is.True);

            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Preset("SpaceNinjaGear", false, [new(extraHand, "Pen", true)]));
            Assert.That(editor.IsShutDown, Is.False);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(target, "back", out var keptPack), Is.True);
            Assert.That(keptPack, Is.EqualTo(pack));

            editor.HandleMessage(new OutfitEditorMessage.Preset("SpaceNinjaGear", false, []));
            Assert.That(editor.IsShutDown, Is.True);
            AssertDroppedNextTo(pack, target);
            var issued = hands.EnumerateHands(target)
                .Select(hand => hands.GetHeldItem(target, hand))
                .OfType<EntityUid>()
                .Select(item => SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID);
            Assert.That(issued, Is.EquivalentTo(new[] { "JetpackBlackFilled", "NinjutsuScroll" }));
        });
    }

    [Test]
    public async Task CopiedEquipmentHandFollowsTheReplacementBackpack()
    {
        const string packPrototype = "ClothingBackpackHarmpack";
        const string extraHand = "extra_hand_1";
        var net = await Spawn("MobHuman", PlayerCoords);
        ServerSetOutfitEui editor = null!;
        EntityUid pack = default, item = default, naturalItem = default;
        string oldHand = null!, naturalHand = null!, issuedHand = null!;
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            pack = EquipForOutfitTest(target, "back", packPrototype);
            var providers = SEntMan.System<ExtraHandsEquipmentSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(providers.TryResolveEquipmentHand(target, "back", extraHand, out oldHand), Is.True);
            var equipmentHands = providers.GetEquipmentHandIds(target);
            naturalHand = hands.EnumerateHands(target).First(id => !equipmentHands.Contains(id));
            var coords = SEntMan.GetComponent<TransformComponent>(target).Coordinates;
            item = SEntMan.SpawnAtPosition("Pen", coords);
            naturalItem = SEntMan.SpawnAtPosition(Hat, coords);
            Assert.That(hands.TryPickup(target, item, oldHand, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(hands.TryPickup(target, naturalItem, naturalHand, checkActionBlocker: false, animate: false), Is.True);

            editor = OpenEditor(net, promote: true);
        });
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            var windows = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot;
            var window = windows.Children.OfType<OutfitEditorWindow>().Single();
            Assert.That(window.IsOpen, Is.True);
            Assert.That(window.FindControl<Button>("CopyButton").Disabled, Is.False);
        });
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var providers = SEntMan.System<ExtraHandsEquipmentSystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            var snapshot = (SetOutfitEuiState) editor.GetNewState();
            Assert.That(snapshot.Equipment.Single(entry => entry.Prototype == "Pen").Slot,
                Is.EqualTo(OutfitItemRules.EquipmentHandKey("back", extraHand)));
            editor.HandleMessage(new OutfitEditorMessage.Custom(snapshot.Equipment));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(providers.TryResolveEquipmentHand(target, "back", extraHand, out issuedHand), Is.True);
            Assert.That(issuedHand, Is.Not.EqualTo(oldHand));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(hands.GetHeldItem(target, issuedHand)!.Value).EntityPrototype?.ID,
                Is.EqualTo("Pen"));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(hands.GetHeldItem(target, naturalHand)!.Value).EntityPrototype?.ID,
                Is.EqualTo(Hat));
            AssertDroppedNextTo(pack, target);
            AssertDroppedNextTo(item, target);
            AssertDroppedNextTo(naturalItem, target);
        });
        await RunTicks(15);
        await Server.WaitAssertion(() =>
        {
            // Clear the issued extra hand before the fixture deletes the body and its containers.
            var target = SEntMan.GetEntity(net);
            Assert.That(SEntMan.System<SharedHandsSystem>().TryDrop(target, issuedHand,
                checkActionBlocker: false, doDropInteraction: false), Is.True);
        });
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
            var shoes = EquipForOutfitTest(target, "shoes", HardBlockingShoes);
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
