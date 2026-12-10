using System.Linq;
using Content.Client._Arcane.Administration.Outfits;
using Content.Client.Lobby.UI.ProfileEditorControls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Administration;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

/// <summary>Exercises the client editor against real mannequin inventory and authoritative refreshes.</summary>
public sealed class OutfitEditorClientTest : InteractionTest
{
    [Test]
    public async Task MannequinEquipsParentSlotsBeforeDependentSlots()
    {
        await Client.WaitAssertion(() =>
        {
            var avatar = new OutfitAvatar();
            var view = avatar.FindControl<ProfilePreviewSpriteView>("SpriteView");
            try
            {
                avatar.Show(HumanoidCharacterProfile.DefaultWithSpecies(),
                    [new("id", "ClownPDA", false), new("jumpsuit", "ClothingUniformJumpsuitColorBlue", false)], []);
                var inventory = CEntMan.System<InventorySystem>();
                Assert.That(inventory.TryGetSlotEntity(view.PreviewDummy, "id", out var card), Is.True);
                Assert.That(CEntMan.GetComponent<MetaDataComponent>(card!.Value).EntityPrototype!.ID, Is.EqualTo("ClownPDA"));
            }
            finally
            {
                view.ClearPreview();
            }
        });
    }

    [Test]
    public async Task ChoosingSameIdPrototypeRetainsDraftButUnbindsLiveCard()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new OutfitEditorWindow();
            var view = window.FindControl<OutfitAvatar>("Avatar").FindControl<ProfilePreviewSpriteView>("SpriteView");
            try
            {
                var state = new SetOutfitEuiState
                {
                    Template = "human",
                    Species = "Human",
                    Equipment = [new("id", "ClownPDA", false), new("jumpsuit", "ClothingUniformJumpsuitColorBlue", false)],
                };
                window.SetTarget(state);
                window.SetCardDraft(new OutfitPdaCard("ClownPDA", new NetEntity(101), "Draft name", "", null, []));
                window.SetDraftItem(("id", false), state.Equipment[0]);
                OutfitPdaCard card = null;
                window.ApplyCustom += (_, edit, _) => card = edit;
                window.Submit();
                Assert.That(card, Is.Not.Null);
                Assert.That(card.FullName, Is.EqualTo("Draft name"));
                Assert.That(card.LiveCard, Is.Null);
            }
            finally
            {
                view.ClearPreview();
            }
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ChangingPresetClearsSelectedEffects(bool jobEffects)
    {
        await Client.WaitAssertion(() =>
        {
            var window = new OutfitEditorWindow();
            var view = window.FindControl<OutfitAvatar>("Avatar").FindControl<ProfilePreviewSpriteView>("SpriteView");
            try
            {
                var effect = new OutfitJobEffect(OutfitJobEffectKind.Implant, "MindShieldImplant");
                window.SetTarget(new SetOutfitEuiState { Template = "human", Species = "Human", JobEffects = [effect] });
                var list = window.FindControl<ItemList>("OutfitList");
                SelectPreset(list, "PassengerGear");
                window.SetDraftEffects(jobEffects, jobEffects ? [] : [effect]);
                SelectPreset(list, "CaptainGear");

                var submitted = false;
                window.ApplyPreset += (_, special, _, _, effects) =>
                {
                    submitted = true;
                    Assert.That(special, Is.False);
                    Assert.That(effects, Is.Empty);
                };
                window.Submit();
                Assert.That(submitted, Is.True);
            }
            finally
            {
                view.ClearPreview();
            }
        });
    }

    [Test]
    public async Task AuthoritativeRefreshReplacesDraftWithEquipmentSnapshot()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new OutfitEditorWindow();
            var view = window.FindControl<OutfitAvatar>("Avatar").FindControl<ProfilePreviewSpriteView>("SpriteView");
            try
            {
                var state = new SetOutfitEuiState { Template = "human", Species = "Human" };
                window.SetTarget(state);
                var list = window.FindControl<ItemList>("OutfitList");
                var apply = window.FindControl<Button>("ApplyButton");
                SelectPreset(list, "PassengerGear");
                Assert.That(apply.Disabled, Is.False);

                state.Equipment = [new("head", "ClothingHeadHatBeret", false)];
                window.SetTarget(state);
                Assert.That(list.GetSelected(), Is.Empty);
                Assert.That(apply.Disabled, Is.True);
                Assert.That(CEntMan.System<InventorySystem>().TryGetSlotEntity(view.PreviewDummy, "head", out var hat), Is.True);
                Assert.That(CEntMan.GetComponent<MetaDataComponent>(hat!.Value).EntityPrototype!.ID,
                    Is.EqualTo("ClothingHeadHatBeret"));
            }
            finally
            {
                view.ClearPreview();
            }
        });
    }

    private static void SelectPreset(ItemList list, string id) =>
        Enumerable.Range(0, list.Count).Select(index => list[index]).First(item => item.Text == id).Selected = true;
}
