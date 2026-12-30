using System.Linq;
using Content.Arcane.Client.Administration.Outfits;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Arcane.GameTicking;
using Content.Server.Access.Systems;
using Content.Server.Administration.Managers;
using SetOutfitEui = Content.Server.Administration.UI.SetOutfitEui;
using Content.Server.EUI;
using Content.Server.Preferences.Managers;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Client.UserInterface.Controls;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class OutfitEditorTest : InteractionTest
{
    private const string Hat = "ClothingHeadHatBeret";
    private const string Shoes = "ClothingShoesColorBlack";

    [TestPrototypes]
    private const string LoadoutPrototypes = """
        - type: playTimeTracker
          id: OutfitEditorTestRoleTime
        - type: job
          id: OutfitEditorTestRole
          name: job-name-passenger
          playTimeTracker: OutfitEditorTestRoleTime
          startingGear: OutfitEditorTestRoleGear
          setPreference: false
        - type: chameleonOutfit
          id: OutfitEditorTestRoleChameleonOutfit
          job: OutfitEditorTestRole
        - type: startingGear
          id: OutfitEditorTestRoleGear
          equipment:
            jumpsuit: ClothingUniformJumpsuitColorGrey
        - type: roleLoadout
          id: JobOutfitEditorTestRole
          groups:
          - OutfitEditorTestBag
        - type: loadoutGroup
          id: OutfitEditorTestBag
          name: generic-unknown
          loadouts:
          - OutfitEditorTestBagDefault
          - OutfitEditorTestBagSelected
        - type: loadout
          id: OutfitEditorTestBagDefault
          equipment:
            back: ClothingBackpack
        - type: loadout
          id: OutfitEditorTestBagSelected
          equipment:
            back: ClothingBackpackSatchel
        """;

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
    public async Task PreviewAndIssueUseOnlyTheTargetsValidatedLoadout()
    {
        const string gear = "OutfitEditorTestRoleGear", roleId = "JobOutfitEditorTestRole",
            group = "OutfitEditorTestBag", choice = "OutfitEditorTestBagSelected";
        const string clownName = "Outfit Test Alias";
        var target = await Spawn("MobHuman", PlayerCoords);
        var other = await Spawn("MobHuman", PlayerCoords);
        var visited = await Spawn("MobHuman", PlayerCoords);
        var session = ServerSession!;
        var preferences = Server.ResolveDependency<IServerPreferencesManager>();
        HumanoidCharacterProfile previous = null!;
        Task save = Task.CompletedTask;
        string customBag = null!, defaultBag = null!;
        var slot = -1;
        Entity<MindComponent>? previousMind = null;
        Entity<MindComponent>? wearerMind = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                var prefs = preferences.GetPreferences(session.UserId);
                slot = prefs.SelectedCharacterIndex;
                previous = prefs.SelectedCharacter;
                var profile = HumanoidCharacterProfile.DefaultWithSpecies();
                var role = new RoleLoadout(roleId);
                role.SetDefault(profile, session, SProtoMan);
                defaultBag = SProtoMan.Index(role.SelectedLoadouts[group].Single().Prototype).Equipment["back"].Id;
                customBag = SProtoMan.Index<LoadoutPrototype>(choice).Equipment["back"].Id;
                Assert.That(customBag, Is.Not.EqualTo(defaultBag));
                role.SelectedLoadouts[group] = [new Loadout { Prototype = choice }];
                var clown = new RoleLoadout("JobClown") { EntityName = clownName };
                // The worn character chose a satchel. The currently selected lobby character did not.
                var worn = profile.WithLoadout(role).WithLoadout(clown);
                var minds = SEntMan.System<SharedMindSystem>();
                minds.TryGetMind(session.UserId, out previousMind);
                wearerMind = minds.CreateMind(session.UserId);
                SEntMan.EnsureComponent<SpawnLoadoutsComponent>(wearerMind.Value.Owner).Selection = (worn.Species, worn.Loadouts);
                minds.TransferTo(wearerMind.Value.Owner, SEntMan.GetEntity(target));
                save = preferences.SetProfile(session.UserId, slot, profile);
            });
            await save;
            await Server.WaitAssertion(() =>
            {
                OpenEditor(target, promote: true);
            });
            await RunTicks(15);
            OutfitEditorWindow Window() => UiMan.WindowRoot.Children.OfType<OutfitEditorWindow>().Single();
            await Client.WaitAssertion(() =>
            {
                var window = Window();
                Assert.That(window.FindControl<CheckBox>("IgnoreLoadout").Pressed, Is.False);
                Assert.That(window.FindControl<CheckBox>("DropReplacedEquipment").Pressed, Is.False);
                window.FindControl<ItemList>("OutfitList").Single(row => row.Metadata is StartingGearPrototype { ID: gear }).Selected = true;
            });
            await RunTicks(15);
            await Server.WaitAssertion(() =>
                Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(SEntMan.GetEntity(target), "back", out _), Is.False,
                    "Preview must not equip the live target."));
            await Client.WaitAssertion(() =>
            {
                var window = Window();
                var name = CProtoMan.Index<EntityPrototype>(customBag).Name;
                Assert.That(window.FindControl<LayoutContainer>("Slots").Children.OfType<OutfitSlotButton>()
                    .Any(button => button.ToolTip?.Contains(name, StringComparison.Ordinal) == true), Is.True);
                window.SetDraftItem(("jumpsuit", false), new OutfitItemSelection("jumpsuit", BlueUniform, false));
                window.Submit();
            });
            await RunTicks(15);
            await Server.WaitAssertion(() =>
            {
                Check(target, "back", customBag);
                Check(target, "jumpsuit", BlueUniform);

                // Same operator, different body with no actor: the operator's satchel must not leak into its outfit.
                OpenEditor(other, promote: true).HandleMessage(new OutfitEditorMessage.Preset(gear, false, []));
                Check(other, "back", defaultBag);

                OpenEditor(target, promote: true).HandleMessage(new OutfitEditorMessage.Preset(gear, false, [], ignoreLoadout: true));
                Check(target, "back", defaultBag);

                var clownEditor = OpenEditor(target, promote: true);
                var wearer = SEntMan.GetEntity(target);
                var card = clownEditor.InspectPdaCard(wearer, "ClownPDA", worn: false);
                Assert.That(card, Is.Not.Null);
                clownEditor.HandleMessage(new OutfitEditorMessage.Preset("ClownGear", false, [], card));
                Assert.That(clownEditor.IsShutDown, Is.True);
                Assert.That(SEntMan.GetComponent<MetaDataComponent>(wearer).EntityName, Is.EqualTo(clownName));
                Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(wearer, "id", out var issuedPda), Is.True);
                Assert.That(SEntMan.System<IdCardSystem>().TryGetIdCard(issuedPda!.Value, out var issuedCard), Is.True);
                Assert.That(issuedCard.Comp.FullName, Is.EqualTo(clownName));

                var minds = SEntMan.System<SharedMindSystem>();
                minds.Visit(wearerMind!.Value.Owner, SEntMan.GetEntity(visited));
                Assert.That(session.AttachedEntity, Is.EqualTo(SEntMan.GetEntity(visited)));
                OpenEditor(visited, promote: true).HandleMessage(new OutfitEditorMessage.Preset(gear, false, []));
                Check(visited, "back", defaultBag);
            });
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                var minds = SEntMan.System<SharedMindSystem>();
                if (wearerMind is { } temporary)
                {
                    if (temporary.Comp.IsVisitingEntity)
                        minds.UnVisit(temporary.Owner);
                    minds.TransferTo(temporary.Owner, null, createGhost: false);
                    minds.SetUserId(temporary.Owner, null);
                    // The detached body still retains LastMind until it is deleted.
                    if (SEntMan.TryGetEntity(target, out var body))
                        SEntMan.DeleteEntity(body);
                    SEntMan.DeleteEntity(temporary.Owner);
                }
                if (previousMind is { } original)
                    minds.SetUserId(original.Owner, session.UserId);
                Server.PlayerMan.SetAttachedEntity(session, SPlayer);
                if (previous != null)
                    save = preferences.SetProfile(session.UserId, slot, previous);
            });
            await save;
            await RunTicks(15);
        }

        void Check(NetEntity net, string slotId, string expected)
        {
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(SEntMan.GetEntity(net), slotId, out var item), Is.True);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(item!.Value).EntityPrototype?.ID, Is.EqualTo(expected));
        }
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
