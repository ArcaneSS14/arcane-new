using System.Linq;
using Content.Arcane.Client.Administration.Outfits;
using Content.Server.Access.Systems;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Administration;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Interaction.Components;
using Content.Shared.Roles;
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
    private static readonly ProtoId<StartingGearPrototype> MonkeyGear = "OutfitEditorTestMonkeyGear";

    [TestPrototypes]
    private const string HardBlockingShoesPrototype = """
        - type: entity
          parent: ClothingShoesColorBlack
          id: OutfitEditorTestHardBlockingShoes
          components:
          - type: SlotBlock
            slots: SOCKS
            selfAccessibleSlots: NONE
        - type: startingGear
          id: OutfitEditorTestMonkeyGear
          equipment:
            head: ClothingHeadHatBeret
            shoes: ClothingShoesColorBlack
            back: ClothingBackpack
            id: PassengerPDA
          inhand: [LuxuryPen, LuxuryPen, LuxuryPen, LuxuryPen]
          storage:
            back: [PenHop]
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
                    [new("id", selectedPda, false), new(hand, "Pen", true)], dropReplacedEquipment: true));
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

            editor.HandleMessage(new OutfitEditorMessage.Preset("SpaceNinjaGear", false, [], dropReplacedEquipment: true));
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
            editor.HandleMessage(new OutfitEditorMessage.Custom(snapshot.Equipment, dropReplacedEquipment: true));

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
    public async Task LiveBlockPreservesItsOldSlotAndAppliesIndependentChanges()
    {
        const string socksPrototype = "ClothingSocksBee";
        var net = await Spawn("MobHuman", PlayerCoords);
        EntityUid oldUniform = default, stainEntity = default, coat = default, hood = default;
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            oldUniform = EquipForOutfitTest(target, "jumpsuit", GrayUniform);
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(oldUniform, "stain", out var stain), Is.True);
            Assert.That(solutions.GetSolutionOwner(stain!.Value), Is.EqualTo(oldUniform));
            Assert.That(solutions.TryAddReagent(stain.Value, "Blood", 1), Is.True);
            stainEntity = stain.Value.Owner;
            var oldSocks = EquipForOutfitTest(target, "socks", socksPrototype);
            var shoes = EquipForOutfitTest(target, "shoes", HardBlockingShoes);
            var mask = EquipForOutfitTest(target, "mask", "ClothingMaskGas");
            coat = EquipForOutfitTest(target, "outerClothing", "ClothingOuterCoatJensen");
            var toggle = SEntMan.GetComponent<ToggleableClothingComponent>(coat);
            hood = toggle.ClothingUid!.Value;
            var toggles = SEntMan.System<ToggleableClothingSystem>();
            toggles.ToggleClothing(target, coat, toggle);
            Assert.That(inventory.TryGetSlotEntity(target, "head", out var deployed), Is.True);
            Assert.That(deployed, Is.EqualTo(hood));
            var editor = OpenEditor(net, promote: true);
            var issuedSocks = new List<EntityUid>();
            void Count(Entity<MetaDataComponent> entity)
            {
                if (entity.Comp.EntityPrototype?.ID == socksPrototype)
                    issuedSocks.Add(entity.Owner);
            }
            SEntMan.EntityInitialized += Count;
            try
            {
                editor.HandleMessage(new OutfitEditorMessage.Custom(
                    [new("socks", socksPrototype, false), new("jumpsuit", "NotARealOutfitItem", false)]));
                Assert.That(issuedSocks, Is.Empty, "Invalid requests may not stage a floor item.");
                Assert.That(inventory.TryGetSlotEntity(target, "jumpsuit", out var unchanged), Is.True);
                Assert.That(unchanged, Is.EqualTo(oldUniform));
                Assert.That(editor.IsShutDown, Is.False);

                // An equipment hook locks the mask after preflight. Keep the deployed assembly through rollback.
                var attempted = new List<EntityUid>();
                void LockMask(Entity<MetaDataComponent> ent)
                {
                    if (ent.Comp.EntityPrototype?.ID is not (Hat or BlueUniform or "ClothingOuterCoatLab" or "ClothingMaskGas"))
                        return;
                    attempted.Add(ent.Owner);
                    SEntMan.EnsureComponent<UnremoveableComponent>(mask);
                }
                SEntMan.EntityInitialized += LockMask;
                try
                {
                    editor.HandleMessage(new OutfitEditorMessage.Custom([new("jumpsuit", BlueUniform, false),
                        new("head", Hat, false), new("outerClothing", "ClothingOuterCoatLab", false), new("mask", "ClothingMaskGas", false)]));
                }
                finally
                {
                    SEntMan.EntityInitialized -= LockMask;
                }
                Assert.That(editor.IsShutDown, Is.False);
                Assert.That(attempted.Count, Is.EqualTo(4));
                Assert.That(attempted.All(entity => !SEntMan.EntityExists(entity)), Is.True);
                Assert.That(inventory.TryGetSlotEntity(target, "jumpsuit", out var restored), Is.True);
                Assert.That(restored, Is.EqualTo(oldUniform));
                Assert.That(inventory.TryGetSlotEntity(target, "mask", out var protectedMask), Is.True);
                Assert.That(protectedMask, Is.EqualTo(mask));
                Assert.That(inventory.TryGetSlotEntity(target, "head", out var keptHood), Is.True);
                Assert.That(keptHood, Is.EqualTo(hood));

                editor.HandleMessage(new OutfitEditorMessage.Custom(
                    [new("jumpsuit", BlueUniform, false), new("socks", socksPrototype, false), new("head", Hat, false),
                     new("outerClothing", "ClothingOuterCoatLab", false)]));
                Assert.That(editor.IsShutDown, Is.True);
                Assert.That(inventory.TryGetSlotEntity(target, "jumpsuit", out var uniform), Is.True);
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(uniform!.Value).EntityPrototype!.ID, Is.EqualTo(BlueUniform));
                Assert.That(inventory.TryGetSlotEntity(target, "socks", out var kept), Is.True);
                Assert.That(kept, Is.EqualTo(oldSocks));
                Assert.That(inventory.TryGetSlotEntity(target, "shoes", out var keptShoes), Is.True);
                Assert.That(keptShoes, Is.EqualTo(shoes));
                AssertDroppedNextTo(issuedSocks.Single(), target);
                Assert.That(inventory.TryGetSlotEntity(target, "outerClothing", out var keptCoat), Is.True);
                Assert.That(keptCoat, Is.EqualTo(coat));
                Assert.That(inventory.TryGetSlotEntity(target, "head", out keptHood), Is.True);
                Assert.That(keptHood, Is.EqualTo(hood));

                // Once folded, the coat can be replaced; its genuine hood remains inside the old garment.
                toggles.ToggleClothing(target, coat, toggle);
                Assert.That(toggle.Container?.ContainedEntity, Is.EqualTo(hood));
                var replace = OpenEditor(net, promote: true);
                replace.HandleMessage(new OutfitEditorMessage.Custom([new("outerClothing", "ClothingOuterCoatLab", false)]));
                Assert.That(replace.IsShutDown, Is.True);
                Assert.That(inventory.TryGetSlotEntity(target, "outerClothing", out var labCoat), Is.True);
                Assert.That(labCoat, Is.Not.EqualTo(coat));
            }
            finally
            {
                SEntMan.EntityInitialized -= Count;
            }
        });
        await RunTicks(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(oldUniform), Is.False);
            Assert.That(SEntMan.EntityExists(stainEntity), Is.False);
            AssertDroppedNextTo(coat, SEntMan.GetEntity(net));
            Assert.That(SEntMan.GetComponent<ToggleableClothingComponent>(coat).Container?.ContainedEntity, Is.EqualTo(hood));
        });
    }

    [Test]
    public async Task MonkeyReceivesEachFinalItemOnceAndKeepsPersonalContents()
    {
        var net = await Spawn("MobMonkey", PlayerCoords);
        EntityUid previousBag = default, personal = default;
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            var hands = SEntMan.System<SharedHandsSystem>();
            previousBag = EquipForOutfitTest(target, "back", "ClothingBackpack");
            // Admin-forced current PDA: no jumpsuit exists to accept its proposed replacement.
            var oldPda = EquipForOutfitTest(target, "id", "PassengerPDA");
            var cards = SEntMan.System<IdCardSystem>();
            Assert.That(cards.TryGetIdCard(oldPda, out var oldCard), Is.True);
            var oldName = oldCard.Comp.FullName;
            personal = SEntMan.SpawnAtPosition("Pen", SEntMan.GetComponent<TransformComponent>(target).Coordinates);
            Assert.That(SEntMan.System<Content.Server.Storage.EntitySystems.StorageSystem>()
                .Insert(previousBag, personal, out _, playSound: false, stackAutomatically: false), Is.True);
            var editor = OpenEditor(net, promote: true);
            var issued = new List<(string Id, EntityUid Entity)>();
            var gear = Server.ProtoMan.Index(MonkeyGear);
            var shoesSlot = gear.Equipment.Keys.Single(slot => slot.Id == "shoes");
            // Exercise a malformed loadout only here, not in every starting-gear prototype validation.
            gear.Storage.Add(shoesSlot, ["Paper"]);
            void Count(Entity<MetaDataComponent> ent) => issued.Add((ent.Comp.EntityPrototype?.ID, ent.Owner));
            SEntMan.EntityInitialized += Count;
            try
            {
                var card = editor.InspectPdaCard(target, "PassengerPDA", worn: false);
                Assert.That(card, Is.Not.Null);
                var preset = new OutfitEditorMessage.Preset(MonkeyGear.Id, false,
                    [new("back", "ClothingBackpackSatchel", false)], card! with { UseCharacterName = false, FullName = "Issued PDA" });
                // A protected old item is a hard rejection, even if other valid items would have landed on the floor.
                SEntMan.EnsureComponent<UnremoveableComponent>(previousBag);
                editor.HandleMessage(preset);
                Assert.That(editor.IsShutDown, Is.False);
                Assert.That(issued, Is.Empty);
                SEntMan.RemoveComponent<UnremoveableComponent>(previousBag);
                editor.HandleMessage(preset);
            }
            finally
            {
                SEntMan.EntityInitialized -= Count;
                gear.Storage.Remove(shoesSlot);
            }
            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(inventory.TryGetSlotEntity(target, "head", out var hat), Is.True);
            Assert.That(issued.Single(x => x.Id == Hat).Entity, Is.EqualTo(hat));
            Assert.That(inventory.TryGetSlotEntity(target, "shoes", out _), Is.False);
            AssertDroppedNextTo(issued.Single(x => x.Id == Shoes).Entity, target);
            AssertDroppedNextTo(issued.Single(x => x.Id == "Paper").Entity, target);
            var floorPda = issued.Single(x => x.Id == "PassengerPDA").Entity;
            AssertDroppedNextTo(floorPda, target);
            Assert.That(cards.TryGetIdCard(floorPda, out var newCard), Is.True);
            Assert.That(newCard.Comp.FullName, Is.EqualTo("Issued PDA"));
            Assert.That(inventory.TryGetSlotEntity(target, "id", out var stillWorn), Is.True);
            Assert.That(stillWorn, Is.EqualTo(oldPda));
            Assert.That(oldCard.Comp.FullName, Is.EqualTo(oldName));
            Assert.That(issued.Any(x => x.Id is "ClothingBackpack" or "PenHop"), Is.False,
                "Neither an overridden bag nor its storage loadout may be spawned.");
            Assert.That(inventory.TryGetSlotEntity(target, "back", out var bag), Is.True);
            Assert.That(issued.Single(x => x.Id == "ClothingBackpackSatchel").Entity, Is.EqualTo(bag));
            var pens = issued.Where(x => x.Id == "LuxuryPen").Select(x => x.Entity).ToHashSet();
            Assert.That(pens.Count, Is.EqualTo(4));
            var handIds = hands.EnumerateHands(target).ToArray();
            var held = handIds.Select(h => hands.GetHeldItem(target, h)).OfType<EntityUid>().Where(pens.Contains).ToHashSet();
            Assert.That(held.Count, Is.EqualTo(Math.Min(pens.Count, handIds.Length)));
            foreach (var pen in pens.Except(held))
                AssertDroppedNextTo(pen, target);
            AssertDroppedNextTo(personal, target);
        });
        await RunTicks(15);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(previousBag), Is.False);
            AssertDroppedNextTo(personal, SEntMan.GetEntity(net));
        });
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
