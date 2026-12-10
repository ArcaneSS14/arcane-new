using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Access.Systems;
using Content.Server.Administration.Managers;
using Content.Server.Administration.UI;
using Content.Server.EUI;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class OutfitEditorTest : InteractionTest
{
    private const string Hat = "ClothingHeadHatBeret";
    private const string Shoes = "ClothingShoesColorBlack";

    [Test]
    public async Task CustomJobEffectCanBeAppliedWithoutChangingOutfit()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Custom([], effects:
                [new(OutfitJobEffectKind.Implant, "MindShieldImplant")]));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(SEntMan.TryGetComponent<ImplantedComponent>(target, out var implants), Is.True);
            Assert.That(implants!.ImplantContainer.ContainedEntities.Any(item =>
                SEntMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == "MindShieldImplant"), Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(target, "id", out _), Is.False);
        });
        await RunTicks(15);
    }

    [TestCase("ClownPDA", false, false)]
    [TestCase("MindShieldImplant", true, false)]
    [TestCase("MindShieldImplant", false, true)]
    public async Task InvalidCustomEffectsCannotPartiallyApplyPreset(string effect, bool presetEffects, bool duplicate)
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var editor = OpenEditor(net, promote: true);
            var entry = new OutfitJobEffect(OutfitJobEffectKind.Implant, effect);
            editor.HandleMessage(new OutfitEditorMessage.Preset("PassengerGear", presetEffects, [],
                effects: duplicate ? [entry, entry] : [entry]));

            Assert.That(editor.IsShutDown, Is.False);
            Assert.That(SEntMan.TryGetComponent<ImplantedComponent>(target, out var implants) &&
                        implants.ImplantContainer.ContainedEntities.Any(), Is.False);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(target, "id", out _), Is.False);
            editor.Close();
        });
        await RunTicks(15);
    }

    [Test]
    public async Task CustomOutfitChangesOnlySelectedSlots()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            var shoes = SEntMan.SpawnAtPosition(Shoes, SEntMan.GetComponent<TransformComponent>(target).Coordinates);
            Assert.That(inventory.TryEquip(target, shoes, "shoes", silent: true, force: true), Is.True);

            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Custom([new("head", Hat, false)]));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(inventory.TryGetSlotEntity(target, "head", out var headgear), Is.True);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(headgear!.Value).EntityPrototype!.ID, Is.EqualTo(Hat));
            Assert.That(inventory.TryGetSlotEntity(target, "shoes", out var keptShoes), Is.True);
            Assert.That(keptShoes, Is.EqualTo(shoes));
        });
        await RunTicks(15);
    }

    [TestCase("head", Shoes)]
    [TestCase("invalid-slot", Hat)]
    [TestCase("head", "NoSuchOutfitItem")]
    public async Task InvalidSelectionDoesNotPartiallyEquip(string slot, string prototype)
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Custom([new("shoes", Shoes, false), new(slot, prototype, false)]));

            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(target, "shoes", out _), Is.False);
            Assert.That(inventory.TryGetSlotEntity(target, "head", out _), Is.False);
            Assert.That(editor.IsShutDown, Is.False);
            editor.Close();
        });
        await RunTicks(15);
    }

    [Test]
    public async Task RejectsAnOperatorWithoutTheSetOutfitPermission()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var editor = OpenEditor(net, promote: false);
            editor.HandleMessage(new OutfitEditorMessage.Custom([new("head", Hat, false)]));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(SEntMan.GetEntity(net), "head", out _), Is.False);
        });
        await RunTicks(15);
    }

    [Test]
    public async Task ClosesWhenTheTargetIsDeleted()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var editor = OpenEditor(net, promote: true);
            SEntMan.DeleteEntity(SEntMan.GetEntity(net));
            Assert.That(editor.IsShutDown, Is.True);
        });
        await RunTicks(15);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task PresetOnlyAppliesJobEffectsWhenEnabled(bool applySpecial)
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Preset("CentcomAdmiralGear", applySpecial, []));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(target, "head", out _), Is.True);
            var shielded = SEntMan.TryGetComponent<ImplantedComponent>(target, out var implant) &&
                           implant.ImplantContainer.ContainedEntities.Any(entity =>
                               SEntMan.GetComponent<MetaDataComponent>(entity).EntityPrototype?.ID == "MindShieldImplant");
            Assert.That(shielded, Is.EqualTo(applySpecial));
        });
        await RunTicks(15);
    }

    [Test]
    public async Task CustomOutfitCanFillAnExistingHand()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var hands = SEntMan.System<SharedHandsSystem>();
            var hand = hands.EnumerateHands(target).First();
            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Custom([new(hand, Hat, true)]));

            Assert.That(editor.IsShutDown, Is.True);
            var held = hands.GetHeldItem(target, hand);
            Assert.That(held, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(held!.Value).EntityPrototype!.ID, Is.EqualTo(Hat));
        });
        await RunTicks(15);
    }

    [Test]
    public async Task PassengerPresetRetainsBaseGearAndAppliesSlotOverrides()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Preset("PassengerGear", false,
                [new("id", "ClownPDA", false), new("jumpsuit", "ClothingUniformJumpsuitColorBlue", false)]));

            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(inventory.TryGetSlotEntity(target, "id", out var pda), Is.True);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(pda!.Value).EntityPrototype!.ID, Is.EqualTo("ClownPDA"));
            Assert.That(inventory.TryGetSlotEntity(target, "jumpsuit", out var jumpsuit), Is.True);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(jumpsuit!.Value).EntityPrototype!.ID,
                Is.EqualTo("ClothingUniformJumpsuitColorBlue"));
            Assert.That(inventory.TryGetSlotEntity(target, "ears", out var ears), Is.True);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(ears!.Value).EntityPrototype!.ID,
                Is.EqualTo("ClothingHeadsetGrey"));
        });
        await RunTicks(15);
    }

    [Test]
    public async Task InvalidPresetOverrideIsRejectedBeforeReplacingGear()
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var inventory = SEntMan.System<InventorySystem>();
            var hat = SEntMan.SpawnAtPosition(Hat, SEntMan.GetComponent<TransformComponent>(target).Coordinates);
            Assert.That(inventory.TryEquip(target, hat, "head", silent: true, force: true), Is.True);

            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Preset("PassengerGear", false, [new("head", Shoes, false)]));

            Assert.That(editor.IsShutDown, Is.False);
            Assert.That(inventory.TryGetSlotEntity(target, "head", out var keptHat), Is.True);
            Assert.That(keptHat, Is.EqualTo(hat));
            Assert.That(inventory.TryGetSlotEntity(target, "id", out _), Is.False);
            editor.Close();
        });
        await RunTicks(15);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ConfiguresCardInsideReplacementPda(bool useCharacterName)
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var editor = OpenEditor(net, promote: true);
            var edit = new OutfitPdaCard("ClownPDA", null, "Custom name", "Laboratory specialist",
                null, ["Chemistry"], useCharacterName);
            editor.HandleMessage(new OutfitEditorMessage.Preset("PassengerGear", false,
                [new("id", "ClownPDA", false)], edit));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(target, "id", out var pda), Is.True);
            Assert.That(SEntMan.System<IdCardSystem>().TryGetIdCard(pda!.Value, out var card), Is.True);
            Assert.That(card.Comp.FullName, Is.EqualTo(useCharacterName
                ? SEntMan.GetComponent<MetaDataComponent>(target).EntityName
                : "Custom name"));
            Assert.That(card.Comp.LocalizedJobTitle, Is.EqualTo("Laboratory specialist"));
            Assert.That(SEntMan.System<AccessSystem>().TryGetTags(card.Owner)!.Select(tag => tag.Id), Does.Contain("Chemistry"));
        });
        await RunTicks(15);
    }

    [Test]
    public async Task OutfitAppliesDisguiseAndCustomNameToTheActualItem()
    {
        const string gloves = "ClothingHandsChameleon";
        const string disguise = "ClothingHandsGlovesColorBlue";
        var net = await Spawn("MobHuman", PlayerCoords);
        var equippedItem = NetEntity.Invalid;
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Custom([new("gloves", gloves, false, "Auxiliary pair", disguise)]));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(target, "gloves", out var item), Is.True);
            equippedItem = SEntMan.GetNetEntity(item!.Value);
            var metadata = SEntMan.GetComponent<MetaDataComponent>(item.Value);
            Assert.That(metadata.EntityPrototype!.ID, Is.EqualTo(gloves));
            Assert.That(metadata.EntityName, Is.EqualTo("Auxiliary pair"));
            Assert.That(SEntMan.System<SharedChameleonClothingSystem>().GetOutfitDisguise(item.Value)?.Id,
                Is.EqualTo(disguise));
        });
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            var name = CEntMan.GetComponent<MetaDataComponent>(CEntMan.GetEntity(equippedItem)).EntityName;
            Assert.That(name, Is.EqualTo("Auxiliary pair"));
        });

        const string nextDisguise = "ClothingHandsGlovesColorBlack";
        await Server.WaitAssertion(() =>
        {
            var item = SEntMan.GetEntity(equippedItem);
            var chameleon = SEntMan.System<SharedChameleonClothingSystem>();
            chameleon.SetSelectedPrototype(item, nextDisguise);
            Assert.That(chameleon.GetOutfitDisguise(item)?.Id, Is.EqualTo(nextDisguise));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(item).EntityName, Is.EqualTo("Auxiliary pair"));
        });
        await RunTicks(15);
        await Client.WaitAssertion(() =>
        {
            var item = CEntMan.GetEntity(equippedItem);
            Assert.That(CEntMan.System<SharedChameleonClothingSystem>().GetOutfitDisguise(item)?.Id,
                Is.EqualTo(nextDisguise));
            Assert.That(CEntMan.GetComponent<MetaDataComponent>(item).EntityName, Is.EqualTo("Auxiliary pair"));
        });
    }

    [TestCase("ClothingHandsGlovesColorBlue", "Wrong slot")]
    [TestCase("ClothingHeadHatBeret", "Wrong disguise")]
    [TestCase(null, "New\nline")]
    public async Task RejectsInvalidItemSettingsBeforeChangingAnySlot(string disguise, string name)
    {
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var editor = OpenEditor(net, promote: true);
            editor.HandleMessage(new OutfitEditorMessage.Custom(
                [new("shoes", Shoes, false), new("head", Hat, false, name, disguise)]));
            Assert.That(editor.IsShutDown, Is.False);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(target, "shoes", out _), Is.False);
            editor.Close();
        });
        await RunTicks(15);
    }

    [Test]
    public async Task EditsAStandaloneIdAndPreservesAnExplicitIconWithoutAJob()
    {
        const string cardPrototype = "PassengerIDCard";
        var net = await Spawn("MobHuman", PlayerCoords);
        await Server.WaitAssertion(() =>
        {
            var target = SEntMan.GetEntity(net);
            var editor = OpenEditor(net, promote: true);
            var edit = new OutfitPdaCard(cardPrototype, null, "Archive visitor", "Independent", null, ["Chemistry"],
                Icon: "JobIconChemist");
            editor.HandleMessage(new OutfitEditorMessage.Custom(
                [new("id", cardPrototype, false), new("jumpsuit", "ClothingUniformJumpsuitColorBlue", false)], edit));

            Assert.That(editor.IsShutDown, Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(target, "id", out var item), Is.True);
            Assert.That(SEntMan.System<IdCardSystem>().TryGetIdCard(item!.Value, out var card), Is.True);
            Assert.That(card.Owner, Is.EqualTo(item.Value));
            Assert.That(card.Comp.FullName, Is.EqualTo("Archive visitor"));
            Assert.That(card.Comp.JobIcon.Id, Is.EqualTo("JobIconChemist"));
        });
        await RunTicks(15);
    }

    private SetOutfitEui OpenEditor(NetEntity target, bool promote)
    {
        var player = Server.PlayerMan.GetSessionById(ClientSession.UserId);
        var admins = Server.ResolveDependency<IAdminManager>();
        if (promote)
            admins.PromoteHost(player);
        else
            admins.DeAdmin(player);

        var editor = new SetOutfitEui(target);
        Server.ResolveDependency<EuiManager>().OpenEui(editor, player);
        return editor;
    }
}
