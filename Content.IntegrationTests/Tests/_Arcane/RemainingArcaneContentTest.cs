// Arcane-Start
#nullable enable
using System.Linq;
using Content.Arcane.Server.Traits;
using Content.Goobstation.Common.Traits.Components;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Body;
using Content.Medical.Shared.Body;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Verbs;
using Content.Trauma.Shared.Power.Components;
using Content.Trauma.Shared.Silicon.Charge;
using Robust.Shared.Containers;
using Robust.Shared.Localization;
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
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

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
        .Sum(e => Server.System<DamageableSystem>().GetTotalDamage(e.AsNullable()).Double());

    [Test]
    public async Task BatteryDrinkerChargesAnInstalledAugmentAndRejectsAMissingCell()
    {
        var map = await Pair.CreateTestMap();
        EntityUid actor = default, augment = default, cell = default, source = default;
        await Server.WaitAssertion(() =>
        {
            actor = SSpawnAtPosition("MobHuman", map.GridCoords);
            augment = SSpawnAtPosition("AugmentPowerCellSlot", map.GridCoords);
            cell = SSpawnAtPosition("PowerCellHigh", map.GridCoords);
            source = SSpawnAtPosition("PowerCellHigh", map.GridCoords);
            SEntMan.EnsureComponent<BatteryDrinkerComponent>(actor);
            SEntMan.EnsureComponent<BatteryDrinkerSourceComponent>(source);
            var containers = Server.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(augment, "cell_slot", out var slot), Is.True);
            Assert.That(containers.Insert(cell, slot!), Is.True);
            var torso = Server.System<BodySystem>().GetOrgan(actor, "Torso");
            Assert.That(torso, Is.Not.Null);
            ProtoId<OrganCategoryPrototype> category = "AugmentPowerCell";
            Assert.That(Server.System<BodyPartSystem>().TryAddSlot(torso!.Value, category), Is.True);
            Assert.That(Server.System<BodySystem>().InsertOrgan(actor, augment), Is.True);
            var battery = Server.System<SharedBatterySystem>();
            battery.SetMaxCharge(cell, 1000f);
            battery.SetCharge(cell, 0f);
            battery.SetCharge(source, 1000f);
            var powerCell = Server.System<PowerCellSystem>();
            Assert.That(powerCell.TryGetBatteryFromSlotOrEntity(actor, out var destination), Is.True);
            Assert.That(destination!.Value.Owner, Is.EqualTo(cell));
            DrinkVerb(actor, source)!.Act!();
        });
        await Pair.RunTicksSync(150);
        await Server.WaitAssertion(() =>
        {
            var battery = Server.System<SharedBatterySystem>();
            Assert.That(battery.GetCharge(cell).Charge, Is.EqualTo(1000f));
            Assert.That(battery.GetCharge(source).Charge, Is.EqualTo(0f));
            Assert.That(Server.System<BodySystem>().RemoveOrgan(actor, augment), Is.True);
            Assert.That(DrinkVerb(actor, source), Is.Null);
        });
    }

    private AlternativeVerb? DrinkVerb(EntityUid actor, EntityUid source)
    {
        var verbs = new GetVerbsEvent<AlternativeVerb>(actor, source, null, null, true, true, true, []);
        SEntMan.EventBus.RaiseLocalEvent(source, verbs);
        var text = Server.Resolve<ILocalizationManager>().GetString("battery-drinker-verb-drink");
        return verbs.Verbs.SingleOrDefault(v => v.Text == text);
    }

    private int PistolsOnMap(Robust.Shared.Map.MapId map) => SEntMan.AllEntities<MetaDataComponent>().Count(e =>
        e.Comp.EntityPrototype?.ID is "WeaponPistolMk58" or "WeaponPistolMk58Gold" &&
        SComp<TransformComponent>(e).MapID == map);
}
// Arcane-End
