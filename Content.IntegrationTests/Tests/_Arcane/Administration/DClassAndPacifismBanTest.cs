#nullable enable
using System.Linq;
using Content.Arcane.Server.Discord;
using Content.Arcane.Shared.Administration;
using Content.Client.Players.PlayTimeTracking;
using Content.Server.Administration.BanList;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Notes;
using Content.Server.Antag.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Server.GameTicking;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Ghost.Roles;
using Content.Server.Mind;
using Content.Server.Station.Systems;
using Content.Shared._Arcane.Administration;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Administration.BanList;
using Content.Shared.Administration.Components;
using Content.Shared.Antag;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.Atmos;
using Content.Shared.CCVar;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.CombatMode;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Preferences.Loadouts.Effects;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Preferences;
using Content.Shared.Revolutionary;
using Content.Shared.Roles;
using Content.Shared.Spawners.Components;
using Content.Shared.Station.Components;
using Content.Shared.Throwing;
using Content.Shared.VendingMachines;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Trauma.Server.BloodCult;
using Content.Trauma.Shared.Ghost;
using Content.Trauma.Shared.Jobs;
using GasCanisterComponent = Content.Shared.Atmos.Piping.Unary.Components.GasCanisterComponent;
using Robust.Server.Console;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest : GameTest
{
    private static readonly ProtoId<JobPrototype> DClassJob = "DClass";
    private static readonly ProtoId<JobPrototype> PassengerJob = "Passenger";
    private static readonly ProtoId<DepartmentPrototype> SecurityDepartment = "Security";
    private static readonly ProtoId<LoadoutGroupPrototype> DClassBackpacks = "DClassBackpacks";
    private static readonly ProtoId<VendingMachineInventoryPrototype> GeneDrobeInventory = "GeneDrobeInventory";

    private EntityUid _body;
    private EntityUid? _previousBody;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };
    private static PoolSettings LobbySettings => new() { InLobby = true, Dirty = true };

    private IBanManager Bans => Server.Resolve<IBanManager>();
    private SharedHandsSystem Hands => SEntMan.System<SharedHandsSystem>();

    [SetUp]
    public override async Task DoSetup()
    {
        await base.DoSetup();
        var map = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            var moles = new float[Atmospherics.AdjustedNumberOfGases];
            moles[(int)Gas.Oxygen] = 21.824779f;
            moles[(int)Gas.Nitrogen] = 82.10312f;
            SEntMan.System<AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false,
                new GasMixture(moles, Atmospherics.T20C));
            _previousBody = ServerSession!.AttachedEntity;
            _body = SSpawnAtPosition("MobHuman", map.GridCoords);
            var minds = SEntMan.System<MindSystem>();
            var mind = minds.TryGetMind(ServerSession.UserId, out var existing, out _)
                ? existing
                : minds.CreateMind(ServerSession.UserId);
            minds.TransferTo(mind!.Value, _body);
            Server.PlayerMan.SetAttachedEntity(ServerSession, _body);
        });
        await Pair.RunTicksSync(3);
    }

    [TearDown]
    public override async Task DoTeardown()
    {
        if (Pair == null)
            return;

        var failed = TestContext.CurrentContext.Result.Outcome.Status == global::NUnit.Framework.Interfaces.TestStatus.Failed;
        var failure = TestContext.CurrentContext.Result.Message;
        var stackTrace = TestContext.CurrentContext.Result.StackTrace;
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, _previousBody));
        try
        {
            await base.DoTeardown();
        }
        finally
        {
            if (failed)
                Assert.Fail($"{failure}\n{stackTrace}");
        }
    }

    [Test]
    [PairConfig(nameof(LobbySettings))]
    public async Task FallbackOverflowJobAndDClassPrototypes()
    {
        await OverrideCVar(Side.Server, CCVars.GameDummyTicker, true);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GameTicker.FallbackOverflowJob.Id, Is.EqualTo("Passenger"));
            var station = CreateStation();
            var stationJobs = SComp<StationJobsComponent>(station);
            Assert.That(stationJobs.SetupAvailableJobs.ContainsKey("DClass"), Is.True);
            Assert.That(stationJobs.OverflowJobs, Does.Not.Contain(new ProtoId<JobPrototype>("DClass")));
            Assert.That(stationJobs.OverflowJobs, Does.Contain(new ProtoId<JobPrototype>("Passenger")));

            var dclass = SProtoMan.Index(DClassJob);
            Assert.That(dclass.RestrictedDClassOnly, Is.True);
            Assert.That(dclass.Access.Any(access => access.Id == "Maintenance"), Is.True);
            Assert.That(dclass.Special.OfType<OrganChipsSpecial>().SelectMany(special => special.Chips)
                .Any(chip => chip.Id == "SkillChipTiderDampener"), Is.True);
            var spawn = SpawnOnMap("SpawnPointPassenger");
            Assert.That(SComp<SpawnPointComponent>(spawn).ExtraJobs, Does.Contain(new ProtoId<JobPrototype>("DClass")));

            var backpacks = SProtoMan.Index(DClassBackpacks);
            Assert.That(backpacks.Loadouts.Select(loadout => loadout.Id), Is.EquivalentTo(new[]
                { "DClassBackpack", "DClassSatchel", "DClassDuffel", "DClassMessenger" }));
            foreach (var id in backpacks.Loadouts)
                Assert.That(SProtoMan.Index(id).Effects.OfType<GroupLoadoutEffect>()
                    .Any(effect => effect.Proto.Id == "DClassBackpackFreedom"), Is.False);
            foreach (var id in new[] { "DClassMask", "DClassGloves", "DClassMantle" })
                Assert.That(SProtoMan.Index<LoadoutPrototype>(id).Effects.OfType<GroupLoadoutEffect>(), Is.Not.Empty);

            var inventory = SProtoMan.Index(GeneDrobeInventory);
            Assert.That(inventory.StartingInventory.ContainsKey("DClassIDCard"), Is.False);
            Assert.That(inventory.EmaggedInventory?.ContainsKey("DClassIDCard") ?? false, Is.False);

            var jobs = SEntMan.System<ServerStationJobsSystem>();
            var profiles = Profiles("DClass");
            Assert.That(jobs.AssignJobs(profiles, [station]).Values.Any(value => value.Item1?.Id == "DClass"), Is.False);

            var probe = SEntMan.System<PunishmentDisarmProbeSystem>();
            probe.ObserveJoinsFor = ServerSession;
            var ticker = SEntMan.System<ServerGameTicker>();
            ticker.MakeJoinGame(ServerSession!, station, "Passenger");
            Assert.That(probe.RoleChecks, Is.EqualTo(1), "The valid late-join control must reach role validation.");
            ticker.MakeJoinGame(ServerSession!, station, "DClass");
            Assert.That(probe.RoleChecks, Is.EqualTo(1), "D-class must be rejected before role validation and spawning.");
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(_body));
            probe.ObserveJoinsFor = null;
        });

        await Client.WaitAssertion(() =>
        {
            var jobs = Client.Resolve<JobRequirementsManager>();
            Assert.That(jobs.IsJobVisible(CProtoMan.Index(DClassJob)), Is.False);
            Assert.That(jobs.IsAllowed(CProtoMan.Index(DClassJob), null, out _), Is.False);
        });
        await AssertOrdinaryGhostRoleVisibility();
    }

    [Test]
    public async Task PacifyBanIsDefaultPacifismOnly()
    {
        var ban = await CreateBan(BanType.Pacifism);
        await Server.WaitAssertion(() =>
        {
            var pacified = SComp<PacifiedComponent>(_body);
            Assert.That(pacified.DisallowAllCombat, Is.False);
            Assert.That(pacified.DisallowDisarm, Is.False);
            Assert.That(SHasComp<DisarmProneComponent>(_body), Is.False);
            Assert.That(SHasComp<AntagImmuneComponent>(_body), Is.False);
            Assert.That(JobBanned("SecurityOfficer"), Is.False);
            Assert.That(JobBanned("Chemist"), Is.False);
            Assert.That(Bans.IsRoleBanned(ServerSession!, new ProtoId<AntagPrototype>("Traitor")), Is.False);

            foreach (var id in new[] { "Beaker", "Syringe" })
            {
                var item = SpawnOnMap(id);
                Assert.That(Hands.TryPickup(_body, item), Is.True, id);
                Assert.That(Hands.TryDrop(_body, item), Is.True);
            }
            var paper = SpawnOnMap("Paper");
            var throwing = new ThrowAttemptEvent(_body, paper);
            SEntMan.EventBus.RaiseLocalEvent(_body, throwing);
            Assert.That(throwing.Cancelled, Is.False);
            var before = new BeforeThrowEvent(paper, Vector2.UnitX, 10f, _body);
            SEntMan.EventBus.RaiseLocalEvent(_body, ref before);
            Assert.That(before.Cancelled, Is.False);
        });

        await Server.WaitAssertion(() =>
        {
            var combat = SComp<CombatModeComponent>(_body);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(_body, true, combat);
            SEntMan.System<SharedCombatModeSystem>().SetCanDisarm(_body, false, combat);
            Assert.That(combat.CombatToggleActionEntity, Is.Not.Null);
            SEntMan.System<SharedActionsSystem>().SetEnabled(combat.CombatToggleActionEntity, false);
        });
        await Pardon(ban);
        await Server.WaitAssertion(() =>
        {
            var combat = SComp<CombatModeComponent>(_body);
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.False);
            Assert.That(combat.CanDisarm, Is.False, "Pardoning must preserve another effect's disarm restriction.");
            Assert.That(SComp<ActionComponent>(combat.CombatToggleActionEntity!.Value).Enabled, Is.False,
                "Pardoning must preserve another effect's disabled combat action.");
            Assert.That(combat.IsInCombatMode, Is.True, "Default pacifism does not own the current combat stance.");
        });
    }

    [Test]
    public async Task HardPacifyBanJobsAntagsAndFullRestrictions()
    {
        EntityUid held = default;
        EntityUid stripTarget = default;
        await Server.WaitAssertion(() =>
        {
            held = SpawnOnMap("Beaker");
            Assert.That(Hands.TryPickup(_body, held), Is.True);
            stripTarget = SpawnOnMap("MobKangaroo");
            var stripText = Server.Resolve<ILocalizationManager>().GetString("strip-verb-get-data-text");
            Assert.That(SEntMan.System<SharedVerbSystem>().GetLocalVerbs(stripTarget, _body, typeof(Verb))
                .Any(verb => verb.Text == stripText), Is.True, "The ordinary player can strip this mob.");
        });
        await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            AssertHardRestrictions(_body);
            Assert.That(Hands.EnumerateHeld(_body), Does.Not.Contain(held));
            foreach (var job in SProtoMan.Index(SecurityDepartment).Roles)
                Assert.That(JobBanned(job.Id), Is.True, job.Id);
            Assert.That(JobBanned("ChiefMedicalOfficer"), Is.True);
            Assert.That(JobBanned("Chemist"), Is.True);
            foreach (var job in new[] { "Passenger", "MedicalDoctor", "StationEngineer" })
                Assert.That(JobBanned(job), Is.False, job);
            foreach (var antag in SProtoMan.EnumeratePrototypes<AntagPrototype>())
                Assert.That(Bans.IsRoleBanned(ServerSession!, new ProtoId<AntagPrototype>(antag.ID)), Is.True, antag.ID);

            foreach (var id in new[] { "Stunbaton", "WeaponPistolMk58", "GrenadeFlashBang", "Beaker", "Pill" })
            {
                var item = SpawnOnMap(id);
                Assert.That(Hands.TryPickup(_body, item), Is.False, id);
                var use = new UseAttemptEvent(_body, item);
                SEntMan.EventBus.RaiseLocalEvent(_body, use);
                Assert.That(use.Cancelled, Is.True, id);
            }
            foreach (var id in new[] { "ChemMaster", "ChemDispenser", "WeldingFuelTank" })
                AssertInteraction(SpawnOnMap(id), true);
            AssertInteraction(SpawnOnMap("MobHuman"), false);
            AssertInteraction(SpawnOnMap("MobGorilla"), false);

            var stripText = Server.Resolve<ILocalizationManager>().GetString("strip-verb-get-data-text");
            Assert.That(SEntMan.System<SharedVerbSystem>().GetLocalVerbs(stripTarget, _body, typeof(Verb))
                .Any(verb => verb.Text == stripText), Is.True,
                "A mob's unarmed combat components must not hide the stripping verb.");

            foreach (var id in new[] { "Pen", "Paper", "FoodBurgerPlain", "Welder", "Syringe", "EmergencyMedipen" })
            {
                var item = SpawnOnMap(id);
                var damage = STryComp<MeleeWeaponComponent>(item, out var melee) ? melee.Damage.GetTotal() : FixedPoint2.Zero;
                TestContext.Out.WriteLine($"{id} melee damage: {damage}");
                Assert.That(damage, Is.LessThan(FixedPoint2.New(10)), id);
                Assert.That(Hands.TryPickup(_body, item), Is.True, id);
                var use = new UseAttemptEvent(_body, item);
                SEntMan.EventBus.RaiseLocalEvent(_body, use);
                Assert.That(use.Cancelled, Is.False, id);
                Assert.That(Hands.TryDrop(_body, item), Is.True);
            }
            foreach (var id in new[] { "KitchenKnife", "Stunbaton", "ToolboxEmergency" })
            {
                var item = SpawnOnMap(id);
                TestContext.Out.WriteLine($"{id} melee damage: {SComp<MeleeWeaponComponent>(item).Damage.GetTotal()}");
                Assert.That(Hands.TryPickup(_body, item), Is.False, id);
            }

            var paper = SpawnOnMap("Paper");
            var throwing = new ThrowAttemptEvent(_body, paper);
            SEntMan.EventBus.RaiseLocalEvent(_body, throwing);
            Assert.That(throwing.Cancelled, Is.True);
            var before = new BeforeThrowEvent(paper, Vector2.UnitX, 10f, _body);
            SEntMan.EventBus.RaiseLocalEvent(_body, ref before);
            Assert.That(before.Cancelled, Is.True);
            var attack = new AttackAttemptEvent(_body);
            SEntMan.EventBus.RaiseLocalEvent(_body, attack);
            Assert.That(attack.Cancelled, Is.True);

            foreach (var id in new[] { "WeaponDisabler", "WeaponEnergyMagnum" })
            {
                var gun = SpawnOnMap(id);
                if (id == "WeaponDisabler")
                    Assert.That(SHasComp<PacifismAllowedGunComponent>(gun), Is.True);
                else
                {
                    var modes = SComp<BatteryWeaponFireModesComponent>(gun);
                    var allowed = -1;
                    for (var index = 0; index < modes.FireModes.Count; index++)
                    {
                        if (!modes.FireModes[index].PacifismAllowedMode)
                            continue;
                        allowed = index;
                        break;
                    }
                    Assert.That(allowed, Is.GreaterThanOrEqualTo(0));
                    Assert.That(SEntMan.System<BatteryWeaponFireModesSystem>().TrySetFireMode((gun, modes), allowed), Is.True);
                }
                var shot = new ShotAttemptedEvent { User = _body, Used = SEntity<GunComponent>(gun) };
                SEntMan.EventBus.RaiseLocalEvent(_body, ref shot);
                Assert.That(shot.Cancelled, Is.True, id);
                Assert.That(SEntMan.System<SharedGunSystem>().AttemptShoot(_body, SEntity<GunComponent>(gun), TestMap!.GridCoords), Is.False, id);
            }

            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            var source = SpawnOnMap("DrinkWaterBottleFull");
            SEntMan.System<OpenableSystem>().SetOpen(source);
            var target = SpawnOnMap("Beaker");
            Assert.That(solutions.TryGetSolution(source, "drink", out var sourceSolution), Is.True);
            Assert.That(solutions.TryGetSolution(target, "beaker", out var targetSolution), Is.True);
            var transfer = new SolutionTransferData(_body, source, sourceSolution!.Value, target, targetSolution!.Value, FixedPoint2.New(5));
            Assert.That(SEntMan.System<SolutionTransferSystem>().Transfer(transfer), Is.EqualTo(FixedPoint2.Zero));
            Assert.That(targetSolution.Value.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.Zero));

            var ingestion = SEntMan.System<IngestionSystem>();
            Assert.That(ingestion.TryIngest(_body, SpawnOnMap("MobHuman"), SpawnOnMap("FoodBurgerPlain")), Is.False);
            var food = SpawnOnMap("FoodBurgerPlain");
            Assert.That(Hands.TryPickup(_body, food), Is.True);
            AssertInteraction(food, false);
            AssertInteraction(SpawnOnMap("MobHuman"), true);
            Assert.That(ingestion.TryIngest(_body, food), Is.True);
            // End the eating action before testing drinking: simultaneous ingestion do-afters are duplicates.
            var doAfter = SComp<DoAfterComponent>(_body);
            foreach (var id in doAfter.DoAfters.Keys.ToArray())
                SEntMan.System<SharedDoAfterSystem>().Cancel(_body, id, doAfter);
            Assert.That(Hands.TryDrop(_body, food), Is.True);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var drink = SpawnOnMap("DrinkJuiceOrangeCarton");
            SEntMan.System<OpenableSystem>().SetOpen(drink);
            Assert.That(Hands.TryPickup(_body, drink), Is.True);
            Assert.That(SEntMan.System<IngestionSystem>().TryIngest(_body, drink), Is.True);
        });
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var jobs = Client.Resolve<JobRequirementsManager>();
            Assert.That(jobs.IsHardPacifismRestricted, Is.True);
            Assert.That(jobs.IsJobVisible(CProtoMan.Index(DClassJob)), Is.False);
        });
    }

    [Test]
    public async Task PlasmaAndTritiumCanisterAndTankRestrictions()
    {
        var dclass = await CreateBan(BanType.DClass);
        await Server.WaitAssertion(() => AssertHardRestrictions(_body));
        await Pardon(dclass);
        await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            var mask = SpawnOnMap("ClothingMaskGas");
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(_body, mask, "mask", force: true), Is.True);
        });
        foreach (var gas in new[] { Gas.Plasma, Gas.Tritium, Gas.Oxygen })
        {
            var blocked = gas != Gas.Oxygen;
            EntityUid canister = default;
            EntityUid tank = default;
            GasCanisterComponent canisterComp = default!;
            double ejectSeconds = 0;
            await Server.WaitAssertion(() =>
            {
                canister = SSpawnAtPosition("StorageCanister", SComp<TransformComponent>(_body).Coordinates.Offset(Vector2.UnitX));
                canisterComp = SComp<GasCanisterComponent>(canister);
                canisterComp.Air.Clear();
                canisterComp.Air.SetMoles(gas, 100);
                AssertInteraction(canister, false);
            });
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                var ui = SEntMan.System<SharedUserInterfaceSystem>();
                Assert.That(ui.TryOpenUi(canister, GasCanisterUiKey.Key, _body), Is.True);
                var pen = SpawnOnMap("Pen");
                Assert.That(Hands.TryPickup(_body, pen), Is.True);
                AssertInteraction(canister, blocked);
                var pulling = SEntMan.System<PullingSystem>();
                Assert.That(pulling.TryStartPull(_body, canister), Is.True, "Pulling remains available while holding a peaceful item.");
                Assert.That(pulling.TryStopPull(canister, SComp<PullableComponent>(canister), _body, ignoreGrab: true), Is.True);
                Assert.That(Hands.TryDrop(_body, pen), Is.True);
            });
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                var oldPressure = canisterComp.ReleasePressure;
                SEntMan.EventBus.RaiseLocalEvent(canister, new GasCanisterChangeReleasePressureMessage(oldPressure + 1) { Actor = _body });
                Assert.That(canisterComp.ReleasePressure, Is.EqualTo(blocked ? oldPressure : oldPressure + 1));
                SEntMan.EventBus.RaiseLocalEvent(canister, new GasCanisterChangeReleaseValveMessage(true) { Actor = _body });
                Assert.That(canisterComp.ReleaseValveOpen, Is.EqualTo(!blocked));

                tank = SpawnOnMap("OxygenTankFilled");
                var tankComp = SComp<GasTankComponent>(tank);
                tankComp.Air.Clear();
                tankComp.Air.SetMoles(gas, 10);
                var slots = SEntMan.System<Content.Shared.Containers.ItemSlots.ItemSlotsSystem>();
                Assert.That(slots.TryInsert(canister, canisterComp.ContainerName, tank, null), Is.True);
                ejectSeconds = canisterComp.GasTankSlot.EjectDelay?.TotalSeconds ?? 0;
                SEntMan.EventBus.RaiseLocalEvent(canister, new GasCanisterHoldingTankEjectMessage { Actor = _body });
            });
            await Pair.RunSeconds((float)ejectSeconds + 1f);
            await Server.WaitAssertion(() =>
            {
                Assert.That(canisterComp.GasTankSlot.Item == tank, Is.EqualTo(blocked));
                if (!blocked)
                    Hands.TryDrop(_body, tank);

                var portable = SpawnOnMap("OxygenTankFilled");
                var portableComp = SComp<GasTankComponent>(portable);
                portableComp.Air.Clear();
                portableComp.Air.SetMoles(gas, 10);
                Assert.That(Hands.TryPickup(_body, portable), Is.EqualTo(!blocked));
                SEntMan.EventBus.RaiseLocalEvent(portable, new GasTankToggleInternalsMessage { Actor = _body });
                Assert.That(portableComp.IsConnected, Is.EqualTo(!blocked));
                var oldTankPressure = portableComp.ReleasePressure;
                SEntMan.EventBus.RaiseLocalEvent(portable, new GasTankSetPressureMessage { Actor = _body, Pressure = oldTankPressure + 1 });
                Assert.That(portableComp.ReleasePressure, Is.EqualTo(blocked ? oldTankPressure : oldTankPressure + 1));
                if (!blocked)
                {
                    Assert.That(SEntMan.System<SharedGasTankSystem>().DisconnectFromInternals(
                        (portable, portableComp), _body, forced: true), Is.True);
                    Hands.TryDrop(_body, portable);
                }
                var tankSystem = SEntMan.System<SharedGasTankSystem>();
                tankSystem.ToggleValve((portable, portableComp), true, _body);
                Assert.That(portableComp.ReleaseValveOpen, Is.EqualTo(!blocked));
                tankSystem.ToggleValve((portable, portableComp), false, _body);
                Assert.That(portableComp.ReleaseValveOpen, Is.False);
                SEntMan.DeleteEntity(portable);
                SEntMan.System<SharedUserInterfaceSystem>().CloseUi(canister, GasCanisterUiKey.Key, _body);
            });
            await Pair.RunUntilSynced();
            await Server.WaitPost(() =>
            {
                SEntMan.DeleteEntity(canister);
                if (SEntMan.EntityExists(tank))
                    SEntMan.DeleteEntity(tank);
            });
        }
    }

    private EntityUid SpawnOnMap(string id) => SSpawnAtPosition(id, TestMap!.GridCoords);

    private EntityUid CreateStation()
    {
        ProtoId<GameMapPrototype> mapId = "Box";
        var map = SProtoMan.Index(mapId);
        var (name, data) = map.Stations.First();
        return SEntMan.System<ServerStationSystem>().InitializeNewStation(data, null, name, map);
    }

    private Dictionary<NetUserId, HumanoidCharacterProfile> Profiles(string job)
    {
        return new Dictionary<NetUserId, HumanoidCharacterProfile>
        {
            [ServerSession!.UserId] = HumanoidCharacterProfile.DefaultWithSpecies()
                .WithJobPriorities([]).WithJobPriority(job, JobPriority.High)
                .WithPreferenceUnavailable(PreferenceUnavailableMode.StayInLobby),
        };
    }

    private bool JobBanned(string job) => Bans.IsRoleBanned(ServerSession!, new ProtoId<JobPrototype>(job));

    private async Task RunServerTask(Func<Task> action)
    {
        Task operation = Task.CompletedTask;
        await Server.WaitPost(() => operation = action());
        for (var tick = 0; tick < 200 && !operation.IsCompleted; tick++)
            await Pair.RunTicksSync(1);
        Assert.That(operation.IsCompleted, Is.True, "The server operation must finish within the simulation budget.");
        await operation;
    }

    private async Task<BanDef> CreateBan(BanType type, uint? minutes = null, string? webhookReason = null)
    {
        BanDef? created = null;
        var manager = (BanManager)Bans;
        void Created(BanDef ban) => created = ban;
        await Server.WaitPost(() => manager.OnBanCreated += Created);
        try
        {
            await RunServerTask(() =>
            {
                var info = new CreateServerBanInfo("Punishment regression test");
                info.AddUser(ServerSession!.UserId, ServerSession.Name);
                info.WithSeverity(NoteSeverity.Minor);
                info.WithWebhookReason(webhookReason);
                if (minutes is { } duration)
                    info.WithMinutes(duration);
                return type switch
                {
                    BanType.DClass => Bans.CreateDClassBan(info),
                    BanType.Pacifism => Bans.CreatePacifismBan(info),
                    BanType.HardPacifism => Bans.CreateHardPacifismBan(info),
                    _ => throw new ArgumentOutOfRangeException(nameof(type)),
                };
            });
        }
        finally
        {
            await Server.WaitPost(() => manager.OnBanCreated -= Created);
        }
        Assert.That(created, Is.Not.Null);
        Assert.That(created!.Id, Is.Not.Null);
        return created;
    }

    private void AssertHardRestrictions(EntityUid body)
    {
        Assert.That(SComp<PacifiedComponent>(body).DisallowAllCombat, Is.True);
        Assert.That(SComp<PacifiedComponent>(body).DisallowDisarm, Is.True);
        Assert.That(SHasComp<DisarmProneComponent>(body), Is.True);
        Assert.That(SHasComp<AntagImmuneComponent>(body), Is.True);
        Assert.That(SComp<PunishmentRestrictionComponent>(body).HardRestricted, Is.True);
    }

    private void AssertInteraction(EntityUid target, bool blocked)
    {
        var interaction = new InteractionAttemptEvent(_body, target);
        SEntMan.EventBus.RaiseLocalEvent(_body, ref interaction);
        Assert.That(interaction.Cancelled, Is.EqualTo(blocked), SToPrettyString(target));
    }
}
