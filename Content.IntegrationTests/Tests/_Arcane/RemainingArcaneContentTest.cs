using System.Linq;
using Content.Arcane.Server.Traits;
using Content.Goobstation.Common.Traits.Components;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Station.Systems;
using Content.Shared.Storage;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class RemainingArcaneContentTest : GameTest
{
    [TestCase("SecurityOfficer", "JobSecurityOfficer")]
    [TestCase("Warden", "JobWarden")]
    [TestCase("HeadOfSecurity", "JobHeadOfSecurity")]
    public async Task ExistingProfilesReceiveExactlyOneDefaultSidearm(string job, string role)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies();
            var oldSelection = new RoleLoadout(role);
            oldSelection.EnsureValid(profile, ServerSession!, SEntMan.EntitySysManager.DependencyCollection);
            Assert.That(oldSelection.SelectedLoadouts["SecuritySidearmArcane"].Single().Prototype,
                Is.EqualTo(new ProtoId<LoadoutPrototype>("SecurityGunMk58Arcane")));
            profile = profile.WithLoadout(oldSelection);
            var wearer = Server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, job, profile, null);
            var inventory = Server.System<InventorySystem>();
            Assert.That(inventory.TryGetSlotEntity(wearer, "pocket1", out var pistol), Is.True);
            Assert.That(SComp<MetaDataComponent>(pistol!.Value).EntityPrototype!.ID, Is.EqualTo("WeaponPistolMk58"));
            Assert.That(PistolsOnMap(map.MapId), Is.EqualTo(1), "Moving the default to a loadout must not drop another pistol.");
        });
    }

    [Test]
    public async Task GoldenSidearmReplacesTheDefaultRatherThanAddingAnotherGun()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies();
            var selection = new RoleLoadout("JobSecurityOfficer");
            selection.SetDefault(profile, ServerSession, SProtoMan, force: true);
            // Equip an already-authorized selection; eligibility is owned by the existing playtime requirement.
            selection.SelectedLoadouts["SecuritySidearmArcane"] = [new Loadout { Prototype = "SecurityGunMk58Gold" }];
            profile = profile.WithLoadout(selection);
            var wearer = Server.System<StationSpawningSystem>().SpawnPlayerMob(map.GridCoords, "SecurityOfficer", profile, null);
            Assert.That(Server.System<InventorySystem>().TryGetSlotEntity(wearer, "pocket1", out var pistol), Is.True);
            Assert.That(SComp<MetaDataComponent>(pistol!.Value).EntityPrototype!.ID, Is.EqualTo("WeaponPistolMk58Gold"));
            Assert.That(PistolsOnMap(map.MapId), Is.EqualTo(1));
        });
    }

    [TestCase("ClothingBeltSecurityFilled")]
    [TestCase("ClothingBeltSecurityWebbingFilled")]
    public async Task BothSecurityBeltsActuallyContainTheOrionGrenades(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var belt = SSpawnAtPosition(prototype, map.GridCoords);
            var contents = SComp<StorageComponent>(belt).Container.ContainedEntities
                .Select(e => SComp<MetaDataComponent>(e).EntityPrototype!.ID).ToArray();
            Assert.That(contents, Does.Contain("GrenadeFlashBang"));
            Assert.That(contents, Does.Contain("TearGasGrenade"));
        });
    }

    [TestCase("Clothwrap", "ClothingShoesClothwrap")]
    [TestCase("PokerChipsBox", "PokerChipsBox")]
    [TestCase("CardBoxBlack", "CardBoxBlack")]
    public async Task RestoredTrinketsAreDeliveredInsideTheBackpack(string loadout, string item)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var wearer = SSpawnAtPosition("MobHuman", map.GridCoords);
            var backpack = SSpawnAtPosition("ClothingBackpack", map.GridCoords);
            var inventory = Server.System<InventorySystem>();
            Assert.That(inventory.TryEquip(wearer, backpack, "back"), Is.True);
            Server.System<StationSpawningSystem>().EquipStartingGear(wearer, SProtoMan.Index<LoadoutPrototype>(loadout));
            var entity = SComp<StorageComponent>(backpack).Container.ContainedEntities.Single();
            Assert.That(SComp<MetaDataComponent>(entity).EntityPrototype!.ID, Is.EqualTo(item));
            if (loadout == "Clothwrap")
            {
                Assert.That(Server.System<SharedHandsSystem>().TryPickupAnyHand(wearer, entity), Is.True);
                Assert.That(inventory.TryEquip(wearer, entity, "shoes"), Is.True);
            }
        });
    }

    [Test]
    public async Task SocialAnxietyReactsToPhysicalHugsAndStopsWhenTraitIsRemoved()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var actor = SSpawnAtPosition("MobHuman", map.GridCoords);
            var hugger = SSpawnAtPosition("MobHuman", map.GridCoords);
            SEntMan.EnsureComponent<SocialAnxietyComponent>(actor);
            var defense = SComp<SocialAnxietyRetaliationComponent>(actor);
            var before = TotalDamage();
            var spectral = new GhostHugSuccessEvent(hugger);
            SEntMan.EventBus.RaiseLocalEvent(actor, ref spectral);
            Assert.That(TotalDamage(), Is.EqualTo(before));
            var self = new InteractionSuccessEvent(actor);
            SEntMan.EventBus.RaiseLocalEvent(actor, ref self);
            Assert.That(TotalDamage(), Is.EqualTo(before));
            var hug = new InteractionSuccessEvent(hugger);
            SEntMan.EventBus.RaiseLocalEvent(actor, ref hug);
            var first = TotalDamage();
            Assert.That(first, Is.GreaterThan(before));
            defense.RepeatChance = 0f;
            SEntMan.EventBus.RaiseLocalEvent(actor, ref hug);
            Assert.That(TotalDamage(), Is.EqualTo(first));
            defense.RepeatChance = 1f;
            SEntMan.EventBus.RaiseLocalEvent(actor, ref hug);
            Assert.That(TotalDamage(), Is.GreaterThan(first));
            SEntMan.RemoveComponent<SocialAnxietyComponent>(actor);
            before = TotalDamage();
            SEntMan.EventBus.RaiseLocalEvent(actor, ref hug);
            Assert.That(TotalDamage(), Is.EqualTo(before));
        });
    }

    private double TotalDamage() => SEntMan.AllEntities<DamageableComponent>()
        .Sum(e => Server.System<DamageableSystem>().GetTotalDamage(e).Double());

    private int PistolsOnMap(Robust.Shared.Map.MapId map) => SEntMan.AllEntities<MetaDataComponent>().Count(e =>
        e.Comp.EntityPrototype?.ID is "WeaponPistolMk58" or "WeaponPistolMk58Gold" &&
        SComp<TransformComponent>(e).MapID == map);
}
