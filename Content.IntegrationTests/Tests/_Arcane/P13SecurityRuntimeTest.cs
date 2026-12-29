#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Resist;
using Content.Server.Station.Systems;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.AlertLevel;
using Content.Shared.Actions;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Electronics;
using Content.Shared.Emp;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Light.Components;
using Content.Shared.Lock;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Radio.Components;
using Content.Shared.Station.Components;
using Content.Shared.Timing.Systems;
using Content.Shared.Turrets;
using Content.Shared.UserInterface;
using Content.Trauma.Common.Carrying;
using Content.Trauma.Common.Inventory;
using Content.Trauma.Shared.Carrying;
using Content.Trauma.Shared.Lockers;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
// Arcane-Start
using Content.Arcane.Shared.Security;
using Robust.Server.GameObjects;
using Robust.Shared.ContentPack;
using Robust.Shared.Utility;
using Robust.Shared.EntitySerialization.Systems;
// Arcane-End

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class P13SecurityRuntimeTest : InteractionTest
{
    private static readonly EntProtoId Jumpsuit = "ClothingUniformJumpsuitColorGrey";
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly ProtoId<LoadoutGroupPrototype> HeadOfSecuritySidearm = "HeadOfSecuritySidearmArcane";

    private EntityCoordinates Center => MapData.GridCoords.Offset(new Vector2(0.5f, 0.5f));

    // Arcane-Start
    [Test]
    public async Task NewPanicButtonSurvivesMapSaveAndLoadWithLegacyDeletionRules()
    {
        await Server.WaitAssertion(() =>
        {
            var maps = SEntMan.System<SharedMapSystem>();
            var loader = SEntMan.System<MapLoaderSystem>();
            var path = new ResPath("/Maps/Test/security-panic-button.yml");
            Server.ResolveDependency<IResourceManager>().UserData.CreateDir(path.Directory);
            var mapEntity = maps.CreateMap(out var mapId);
            SEntMan.SpawnAttachedTo("SecurityPanicButton", new EntityCoordinates(mapEntity, Vector2.Zero));
            Assert.That(loader.TrySaveMap(mapId, path), Is.True);
            maps.DeleteMap(mapId);
            Assert.That(loader.TryLoadMap(path, out var loaded, out _), Is.True);
            var count = 0;
            var buttons = SEntMan.EntityQueryEnumerator<PanicButtonComponent, TransformComponent>();
            while (buttons.MoveNext(out _, out _, out var transform))
            {
                if (transform.MapID == loaded!.Value.Comp.MapId)
                    count++;
            }
            Assert.That(count, Is.EqualTo(1));
            maps.DeleteMap(loaded!.Value.Comp.MapId);
        });
    }
    // Arcane-End

    [Test]
    public async Task ActivatableUiOpenUsesItemAndOccupancyRequirements()
    {
        await Server.WaitAssertion(() =>
        {
            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            var user = SEntMan.SpawnAttachedTo("InteractionTestMob", Center);
            var other = SEntMan.SpawnAttachedTo("InteractionTestMob", Center);
            var board = SEntMan.SpawnAttachedTo("DoorElectronics", Center);
            var activation = SEntMan.GetComponent<ActivatableUIComponent>(board);
            activation.SingleUser = true;
            Enum key = DoorElectronicsConfigurationUiKey.Key;

            Assert.That(ui.TryOpenUi(board, key, user), Is.False);
            Assert.That(activation.CurrentSingleUser, Is.Null);

            foreach (var actor in new[] { user, other })
            {
                var tool = SEntMan.SpawnAttachedTo("Multitool", Center);
                Assert.That(HandSys.TryPickupAnyHand(actor, tool, checkActionBlocker: false, animate: false), Is.True);
            }

            activation.AdminOnly = true;
            Assert.That(ui.TryOpenUi(board, key, user), Is.False);
            Assert.That(activation.CurrentSingleUser, Is.Null);
            activation.AdminOnly = false;

            Assert.That(ui.TryOpenUi(board, key, user), Is.True);
            Assert.That(activation.CurrentSingleUser, Is.EqualTo(user));
            Assert.That(ui.TryOpenUi(board, key, other), Is.False);
            Assert.That(activation.CurrentSingleUser, Is.EqualTo(user));
            ui.CloseUi(board, key, user);
            Assert.That(activation.CurrentSingleUser, Is.Null);
            Assert.That(ui.TryOpenUi(board, key, other), Is.True);
            ui.CloseUi(board, key, other);
            Assert.That(activation.CurrentSingleUser, Is.Null);

            var map = SEntMan.SpawnAttachedTo("HandheldStationMapUnpowered", Center);
            var mapActivation = SEntMan.GetComponent<ActivatableUIComponent>(map);
            Assert.That(ui.TryOpenUi(map, mapActivation.Key, SPlayer), Is.False);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, map, checkActionBlocker: false, animate: false), Is.True);
            Assert.That(ui.TryOpenUi(map, mapActivation.Key, SPlayer), Is.True);
            ui.CloseUi(map, mapActivation.Key, SPlayer);
            Assert.That(mapActivation.CurrentSingleUser, Is.Null);
        });
    }

    [Test]
    public async Task DeniedPanicButtonUseDoesNotStartCooldown()
    {
        await Server.WaitAssertion(() =>
        {
            var stations = SEntMan.System<ServerStationSystem>();
            var station = SEntMan.SpawnAttachedTo(new EntProtoId("TestStation"), Center);
            stations.AddGridToStation(station, MapData.Grid);
            var user = SEntMan.SpawnAttachedTo(Human, Center);
            var button = SEntMan.SpawnAttachedTo(new EntProtoId("SecurityPanicButton"), Center); // Arcane-Edit
            SEntMan.AddComponent<TelecomExemptComponent>(button);
            var receiver = SEntMan.SpawnAttachedTo(null, Center);
            SEntMan.AddComponent<ActiveRadioComponent>(receiver).ReceiveAllChannels = true;
            var probe = SEntMan.AddComponent<P09RadioProbeComponent>(receiver);
            probe.ExpectedSource = button;
            var hands = SEntMan.System<SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(user, button, checkActionBlocker: false), Is.True);
            Assert.That(SEntMan.System<SharedInteractionSystem>().UseInHandInteraction(user, button), Is.True);
            Assert.That(SEntMan.System<UseDelaySystem>().IsDelayed(button), Is.False);
            Assert.That(probe.Channels, Is.Empty);
        });
    }

    [Test]
    public async Task AuthorizedPanicButtonOnlyAlertsItsStationAndStartsCooldown()
    {
        await Server.WaitAssertion(() =>
        {
            var stations = SEntMan.System<ServerStationSystem>();
            var station = SEntMan.SpawnAttachedTo(new EntProtoId("TestStation"), Center);
            var otherStation = SEntMan.SpawnAttachedTo(new EntProtoId("TestStation"), Center);
            stations.AddGridToStation(station, MapData.Grid);

            var user = SEntMan.SpawnAttachedTo(Human, Center);
            var id = SEntMan.SpawnAttachedTo(new EntProtoId("SecurityIDCard"), Center);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(user, id, "id", force: true), Is.True);
            var button = SEntMan.SpawnAttachedTo(new EntProtoId("SecurityPanicButton"), Center); // Arcane-Edit
            Assert.That(SEntMan.System<SharedHandsSystem>().TryPickupAnyHand(user, button, checkActionBlocker: false), Is.True);
            SEntMan.AddComponent<TelecomExemptComponent>(button);

            var localReceiver = SEntMan.SpawnAttachedTo(null, Center);
            var distantReceiver = SEntMan.SpawnAttachedTo(null, Center);
            var distantTracker = SEntMan.AddComponent<StationTrackerComponent>(distantReceiver);
            stations.SetStation((distantReceiver, distantTracker), otherStation);
            SEntMan.AddComponent<ActiveRadioComponent>(localReceiver).ReceiveAllChannels = true;
            SEntMan.AddComponent<ActiveRadioComponent>(distantReceiver).ReceiveAllChannels = true;
            var localProbe = SEntMan.AddComponent<P09RadioProbeComponent>(localReceiver);
            var distantProbe = SEntMan.AddComponent<P09RadioProbeComponent>(distantReceiver);
            localProbe.ExpectedSource = distantProbe.ExpectedSource = button;

            var interaction = SEntMan.System<SharedInteractionSystem>();
            Assert.That(interaction.UseInHandInteraction(user, button), Is.True);
            Assert.That(SEntMan.System<UseDelaySystem>().IsDelayed(button), Is.True);
            Assert.That(interaction.UseInHandInteraction(user, button), Is.True);
            Assert.That(localProbe.Channels, Is.EqualTo(new[] { "Security" }));
            Assert.That(distantProbe.Channels, Is.Empty);
        });
    }

    [Test]
    public async Task HeadOfSecuritySidearmContainsVP78FirstAndOfficerChoices()
    {
        await Server.WaitAssertion(() =>
        {
            var proto = Server.ResolveDependency<IPrototypeManager>();
            var vp78 = new ProtoId<LoadoutPrototype>("SecurityGunVP78Arcane");
            var officer = proto.Index(new ProtoId<LoadoutGroupPrototype>("SecuritySidearmArcane")).Loadouts;
            Assert.That(proto.Index(HeadOfSecuritySidearm).Loadouts, Is.EqualTo(new[] { vp78 }.Concat(officer)));

            var selected = new RoleLoadout(new ProtoId<RoleLoadoutPrototype>("JobHeadOfSecurity"));
            selected.SetDefault(new HumanoidCharacterProfile(), null, proto);
            Assert.That(selected.SelectedLoadouts[HeadOfSecuritySidearm].Single().Prototype, Is.EqualTo(vp78));
        });
    }

    [TestCase("SecurityCadet", "SecurityStunWeaponArcane", "SecurityDisablerArcane", "SecurityTaserArcane", "pocket1", null, "SecurityOuterClothing")]
    [TestCase("SecurityOfficer", "SecurityStunWeaponArcane", "SecurityDisablerArcane", "SecurityTaserArcane", "pocket1", "SecuritySidearmArcane", "SecurityBelt")]
    [TestCase("Warden", "SecurityStunWeaponArcane", "SecurityDisablerArcane", "SecurityTaserArcane", "pocket1", "SecuritySidearmArcane", "SecurityShoes")]
    [TestCase("Detective", "SecurityStunWeaponArcane", "SecurityDisablerArcane", "SecurityTaserArcane", "pocket1", null, "SecurityShoes")]
    [TestCase("HeadOfSecurity", "SecurityStunWeaponArcane", "SecurityDisablerArcane", "SecurityTaserArcane", "pocket1", "HeadOfSecuritySidearmArcane", "HeadofSecurityMask")]
    [TestCase("Brigmedic", "BrigmedicStunWeaponArcane", "BrigmedicDisablerArcane", "BrigmedicTaserArcane", "pocket2", null, "SecurityMelee")]
    public async Task SecurityStunWeaponChoiceUsesTheOriginalPocket(
        string jobId, string groupId, string disablerId, string taserId, string pocket,
        string? lethalGroupId, string gearAnchorId)
    {
        await Server.WaitAssertion(() =>
        {
            var proto = Server.ResolveDependency<IPrototypeManager>();
            var job = proto.Index(new ProtoId<JobPrototype>(jobId));
            var roleId = new ProtoId<RoleLoadoutPrototype>("Job" + jobId);
            var groupIdTyped = new ProtoId<LoadoutGroupPrototype>(groupId);
            var group = proto.Index(groupIdTyped);
            var disabler = new ProtoId<LoadoutPrototype>(disablerId);
            var taser = new ProtoId<LoadoutPrototype>(taserId);
            var slot = new ProtoId<InventorySlotPrototype>(pocket);

            var groups = proto.Index(roleId).Groups;
            var anchorIndex = groups.IndexOf(new ProtoId<LoadoutGroupPrototype>(gearAnchorId));
            var stunIndex = groups.IndexOf(groupIdTyped);
            Assert.That(anchorIndex, Is.GreaterThanOrEqualTo(0));
            Assert.That(groups.Count(id => id == groupIdTyped), Is.EqualTo(1));
            Assert.That(stunIndex, Is.EqualTo(anchorIndex + 1));

            var lastWeaponIndex = stunIndex;
            if (lethalGroupId != null)
            {
                var lethal = new ProtoId<LoadoutGroupPrototype>(lethalGroupId);
                Assert.That(groups.Count(id => id == lethal), Is.EqualTo(1));
                lastWeaponIndex = groups.IndexOf(lethal);
                Assert.That(lastWeaponIndex, Is.EqualTo(stunIndex + 1));
            }
            else
            {
                Assert.That(groups.Contains(new ProtoId<LoadoutGroupPrototype>("SecuritySidearmArcane")), Is.False);
                Assert.That(groups.Contains(HeadOfSecuritySidearm), Is.False);
            }

            foreach (var auxiliary in new[] { "AssistiveItems", "SurvivalSecurity", "Trinkets" })
                Assert.That(lastWeaponIndex, Is.LessThan(groups.IndexOf(new ProtoId<LoadoutGroupPrototype>(auxiliary))));
            Assert.That(group.MinLimit, Is.EqualTo(1));
            Assert.That(group.MaxLimit, Is.EqualTo(1));
            Assert.That(group.Loadouts, Is.EqualTo(new[] { disabler, taser }));
            Assert.That(proto.Index(job.StartingGear!.Value).Equipment.ContainsKey(slot), Is.False);
            Assert.That(proto.Index(disabler).Equipment[slot].Id, Is.EqualTo("WeaponDisabler"));
            Assert.That(proto.Index(taser).Equipment[slot].Id, Is.EqualTo("WeaponTaser"));
            Assert.That(proto.Index(disabler).Equipment, Has.Count.EqualTo(1));
            Assert.That(proto.Index(taser).Equipment, Has.Count.EqualTo(1));

            var selected = new RoleLoadout(roleId);
            selected.SetDefault(new HumanoidCharacterProfile(), null, proto);
            Assert.That(selected.SelectedLoadouts[groupIdTyped].Single().Prototype, Is.EqualTo(disabler));
            Assert.That(selected.AddLoadout(groupIdTyped, taser, proto), Is.True);
            Assert.That(selected.SelectedLoadouts[groupIdTyped].Single().Prototype, Is.EqualTo(taser));
        });
    }

    [Test]
    public async Task StunnerSafeContainsTwoDisablersTwoTasersAndOneSmg()
    {
        await Server.WaitAssertion(() =>
        {
            var safe = SEntMan.SpawnAttachedTo("GunSafeStunnerSecure", Center);
            var containers = SEntMan.System<SharedContainerSystem>();
            Assert.That(containers.TryGetContainer(safe, "entity_storage", out var container), Is.True);
            var contents = container!.ContainedEntities.Select(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype!.ID);
            Assert.That(contents, Is.EquivalentTo(new[]
            {
                "WeaponDisabler", "WeaponDisabler", "WeaponTaser", "WeaponTaser", "WeaponDisablerSMG"
            }));
        });
    }

    [Test]
    public async Task ArmorySafeOverridePreservesAccessAndAlertRestrictions()
    {
        await Server.WaitAssertion(() =>
        {
            var station = SEntMan.SpawnAttachedTo("TestStation", Center);
            SEntMan.System<ServerStationSystem>().AddGridToStation(station, MapData.Grid);
            var alerts = SEntMan.System<AlertLevelSystem>();
            var access = SEntMan.System<AccessReaderSystem>();
            var locks = SEntMan.System<LockSystem>();
            var inventory = SEntMan.System<InventorySystem>();

            var users = new[]
            {
                (Card: "CaptainIDCard", Armory: true, Bypass: true),
                (Card: "CentcomIDCard", Armory: true, Bypass: true),
                (Card: "HoSIDCard", Armory: true, Bypass: false),
                (Card: "WardenIDCard", Armory: true, Bypass: false),
                (Card: "SecurityIDCard", Armory: false, Bypass: false),
            }.Select(role =>
            {
                var user = SEntMan.SpawnAttachedTo(Human, Center);
                var card = SEntMan.SpawnAttachedTo(new EntProtoId(role.Card), Center);
                Assert.That(inventory.TryEquip(user, card, "id", force: true), Is.True, role.Card);
                return (role.Card, Uid: user, Id: card, role.Armory, role.Bypass);
            }).ToArray();

            var safes = new[]
            {
                (Proto: "GunSafePistolSecureBlue", Blue: true),
                (Proto: "GunSafeSpecialEquipmentSecureAmber", Blue: true),
                (Proto: "GunSafeSubMachineGunSecureAmber", Blue: false),
            }.Select(safe => (safe.Proto, Uid: SEntMan.SpawnAttachedTo(new EntProtoId(safe.Proto), Center), safe.Blue)).ToArray();

            foreach (var safe in safes)
            {
                var alertLock = SComp<StationAlertLevelLockComponent>(safe.Uid);
                Assert.That(alertLock.Enabled, Is.True, safe.Proto);
                Assert.That(alertLock.StationId, Is.EqualTo(station), safe.Proto);

                // Command IDs also include Armory. Verify each permitted tag independently.
                var reader = SComp<AccessReaderComponent>(safe.Uid);
                foreach (var tag in new ProtoId<AccessLevelPrototype>[] { "Armory", "Captain", "CentralCommand" })
                    Assert.That(access.AreAccessTagsAllowed(new[] { tag }, reader), Is.True, $"{safe.Proto}: {tag}");
                Assert.That(access.AreAccessTagsAllowed(new ProtoId<AccessLevelPrototype>[] { "Security" }, reader), Is.False, safe.Proto);
            }

            var ordinarySafe = SEntMan.SpawnAttachedTo("GunSafeStunnerSecure", Center);
            Assert.That(SEntMan.HasComponent<StationAlertLevelLockComponent>(ordinarySafe), Is.False);
            var ordinaryReader = SComp<AccessReaderComponent>(ordinarySafe);
            Assert.That(access.AreAccessTagsAllowed(new ProtoId<AccessLevelPrototype>[] { "Armory" }, ordinaryReader), Is.True);
            Assert.That(access.AreAccessTagsAllowed(new ProtoId<AccessLevelPrototype>[] { "Security" }, ordinaryReader), Is.False);

            foreach (var level in new[] { "Green", "Blue", "Yellow", "Violet", "Amber", "Red" })
            {
                alerts.SetLevel(station, level, playSound: false, announce: false, force: true);
                foreach (var safe in safes)
                {
                    foreach (var user in users)
                    {
                        var context = $"{safe.Proto}, {level}, {user.Card}";
                        var allowed = user.Bypass || user.Armory && (level == "Amber" || level == "Red" || safe.Blue && (level == "Blue" || level == "Violet"));
                        Assert.That(locks.IsLocked(safe.Uid), Is.True, context);
                        Assert.That(locks.TryUnlock(safe.Uid, user.Uid), Is.EqualTo(allowed), context);
                        Assert.That(locks.IsLocked(safe.Uid), Is.EqualTo(!allowed), context);
                        if (allowed)
                            Assert.That(locks.TryLock(safe.Uid, user.Uid), Is.True, context);
                    }
                }
            }

            var amberSafe = safes.Single(safe => !safe.Blue).Uid;
            var warden = users.Single(user => user.Card == "WardenIDCard").Uid;
            Assert.That(locks.TryUnlock(amberSafe, warden), Is.True);
            alerts.SetLevel(station, "Green", playSound: false, announce: false, force: true);
            Assert.That(locks.TryLock(amberSafe, warden), Is.True, "Downgrade must still allow re-locking.");
            Assert.That(locks.TryUnlock(ordinarySafe, warden), Is.True, "Ordinary safes must still allow Armory access in Green.");
            Assert.That(locks.TryLock(ordinarySafe, warden), Is.True);
            Assert.That(locks.TryUnlock(amberSafe, warden), Is.False);

            // Centcom's normal ID also carries Captain access; exercise CentralCommand alone.
            var centcom = users[1];
            Assert.That(SEntMan.System<SharedAccessSystem>().TrySetTags(centcom.Id, ["CentralCommand"]), Is.True);
            Assert.That(locks.TryUnlock(amberSafe, centcom.Uid), Is.True);
            Assert.That(locks.TryLock(amberSafe, centcom.Uid), Is.True);

            // The alert bypass must not override a rejection by the ordinary reader.
            var captain = users[0].Uid;
            var amberReader = (amberSafe, SComp<AccessReaderComponent>(amberSafe));
            access.AddDenyTag(amberReader, "Captain");
            Assert.That(locks.CanToggleLock(amberSafe, captain), Is.True);
            Assert.That(locks.TryUnlock(amberSafe, captain), Is.False);
            Assert.That(locks.IsLocked(amberSafe), Is.True);
            access.ClearDenyTags(amberReader);
            Assert.That(locks.TryUnlock(amberSafe, captain), Is.True);
        });
    }

    [Test]
    public async Task RepeatedEmpRestoresOriginalSuitSensorMode()
    {
        EntityUid uniform = default;
        await Server.WaitAssertion(() =>
        {
            uniform = SEntMan.SpawnAttachedTo(Jumpsuit, Center);
            var sensors = SEntMan.System<SharedSuitSensorSystem>();
            var emp = SEntMan.System<SharedEmpSystem>();
            sensors.SetSensor(uniform, SuitSensorMode.SensorVitals);
            var user = SEntMan.SpawnAttachedTo(Human, Center);
            var change = new SuitSensorChangeDoAfterEvent(SuitSensorMode.SensorCords);
            var doAfter = new DoAfterArgs(SEntMan, user, 0.5f, change, uniform, target: uniform);
            Assert.That(SEntMan.System<SharedDoAfterSystem>().TryStartDoAfter(doAfter), Is.True);
            Assert.That(emp.TryEmpEffects(uniform, 0, TimeSpan.FromSeconds(1)), Is.True);
            Assert.That(SEntMan.GetComponent<SuitSensorComponent>(uniform).Mode, Is.EqualTo(SuitSensorMode.SensorOff));
        });

        await RunSeconds(0.7f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SuitSensorComponent>(uniform).Mode, Is.EqualTo(SuitSensorMode.SensorOff));
            Assert.That(SEntMan.System<SharedEmpSystem>().TryEmpEffects(uniform, 0, TimeSpan.FromSeconds(2)), Is.True);
        });

        await RunSeconds(2.2f);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<SuitSensorComponent>(uniform).Mode, Is.EqualTo(SuitSensorMode.SensorVitals)));
    }

    [Test]
    public async Task MovementEscapesBeingCarriedAndClearsBothSides()
    {
        EntityUid carrier = default;
        EntityUid carried = default;
        await Server.WaitAssertion(() =>
        {
            carrier = SEntMan.SpawnAttachedTo(Human, Center);
            carried = SEntMan.SpawnAttachedTo(Human, Center);
            var carrying = SEntMan.System<CarryingSystem>();
            Assert.That(carrying.TryCarry(carrier, carried), Is.True);
            Assert.That(carrying.GetCarrier(carried), Is.EqualTo(carrier));
            var mover = SEntMan.GetComponent<InputMoverComponent>(carried);
            mover.HeldMoveButtons = MoveButtons.Up;
            var input = new MoveInputEvent((carried, mover), MoveButtons.None, Direction.North, true);
            SEntMan.EventBus.RaiseLocalEvent(carried, ref input);
        });

        await RunSeconds(5.2f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<CarryingSystem>().GetCarrier(carried), Is.Null);
            Assert.That(SEntMan.HasComponent<CarryingComponent>(carrier), Is.False);
            Assert.That(SEntMan.System<SharedHandsSystem>().EnumerateHeld(carrier), Is.Empty);
        });
    }
}
