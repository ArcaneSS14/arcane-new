#nullable enable
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Content.Arcane.Server.Discord;
using Content.Client.Players.PlayTimeTracking;
using Content.Server.Administration.BanList;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Notes;
using Content.Server.Antag.Components;
using Content.Server.Database;
using Content.Server.EUI;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Ghost.Roles;
using Content.Server.Station.Systems;
using Content.Shared._Arcane.Administration;
using Content.Shared.Administration.BanList;
using Content.Shared.Administration.Components;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.CombatMode;
using Content.Shared.Database;
using Content.Shared.Preferences;
using Content.Shared.Revolutionary;
using Content.Shared.Roles;
using Content.Shared.Store;
using Content.Shared.Weapons.Melee;
using Content.Trauma.Common.CCVar;
using Content.Trauma.Server.BloodCult;
using Content.Trauma.Shared.BloodCult.Gamerule;
using Robust.Server.Console;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    private static readonly ProtoId<ListingPrototype> DClassReinforcementListing = "ReinforcementBeaconDClass";
    [Test]
    public async Task DClassBanJobsGhostRolesInRoundAndPardonTrigger()
    {
        var ban = await CreateBan(BanType.DClass);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(_body));
            AssertHardRestrictions(_body);
            Assert.That(SComp<PunishmentRestrictionComponent>(_body).DClassRestricted, Is.True);
            foreach (var job in SProtoMan.EnumeratePrototypes<JobPrototype>())
                Assert.That(JobBanned(job.ID), Is.EqualTo(job.ID != "DClass"), job.ID);
            foreach (var antag in SProtoMan.EnumeratePrototypes<AntagPrototype>())
                Assert.That(Bans.IsRoleBanned(ServerSession, new ProtoId<AntagPrototype>(antag.ID)), Is.True, antag.ID);
            Assert.That(Bans.GetJobBans(ServerSession.UserId), Does.Not.Contain(new ProtoId<JobPrototype>("DClass")));
            Assert.That(Bans.GetRoleBans(ServerSession.UserId), Does.Not.Contain(new BanRoleDef(BanManager.DbTypeJob, "DClass")));

            var station = CreateStation();
            var jobs = SEntMan.System<ServerStationJobsSystem>();
            var profiles = Profiles("Captain");
            var assigned = jobs.AssignJobs(profiles, [station]);
            jobs.AssignOverflowJobs(ref assigned, profiles.Keys, profiles, [station]);
            Assert.That(assigned[ServerSession.UserId].Item1?.Id, Is.EqualTo("DClass"));

            var rev = new AttemptConvertRevolutionaryEvent(false);
            SEntMan.EventBus.RaiseLocalEvent(_body, ref rev);
            Assert.That(rev.Cancelled, Is.True);
            var rule = SpawnOnMap("BloodCult");
            Assert.That(SHasComp<BloodCultRuleComponent>(rule), Is.True);
            Assert.That(SEntMan.System<ServerBloodCultSystem>().Convert(rule, _body), Is.False);
        });

        await Pair.RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var jobs = Client.Resolve<JobRequirementsManager>();
            Assert.That(jobs.IsDClassRestricted, Is.True);
            Assert.That(jobs.IsJobVisible(CProtoMan.Index(DClassJob)), Is.True);
            Assert.That(jobs.IsAllowed(CProtoMan.Index(DClassJob), null, out _), Is.True);
            Assert.That(jobs.IsAllowed(CProtoMan.Index(PassengerJob), null, out _), Is.False);
        });

        var oldBody = _body;
        await Server.WaitAssertion(() =>
        {
            _body = SpawnOnMap("MobHuman");
            Server.PlayerMan.SetAttachedEntity(ServerSession!, _body);
            AssertHardRestrictions(_body);
            Assert.That(SHasComp<PunishmentRestrictionComponent>(oldBody), Is.False);
        });
        await AssertDClassGhostRoleAccess();
        await Pardon(ban);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<PunishmentRestrictionComponent>(_body), Is.False);
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.False);
            Assert.That(SHasComp<DisarmProneComponent>(_body), Is.False);
            Assert.That(SHasComp<AntagImmuneComponent>(_body), Is.False);
        });
    }

    [Test]
    public async Task PardonDowngradesAndPreservesForeignEffects()
    {
        await Server.WaitPost(() =>
        {
            SEnsureComp<PacifiedComponent>(_body);
            SEnsureComp<DisarmProneComponent>(_body);
            SEnsureComp<AntagImmuneComponent>(_body);
        });
        var ordinary = await CreateBan(BanType.Pacifism);
        var hard = await CreateBan(BanType.HardPacifism);
        var dclass = await CreateBan(BanType.DClass);
        await Server.WaitAssertion(() => Assert.That(Bans.GetHighestActivePunishmentBan(ServerSession!)?.Type, Is.EqualTo(BanType.DClass)));
        await Pardon(dclass);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bans.GetHighestActivePunishmentBan(ServerSession!)?.Type, Is.EqualTo(BanType.HardPacifism));
            AssertHardRestrictions(_body);
        });
        await Pardon(hard);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bans.GetHighestActivePunishmentBan(ServerSession!)?.Type, Is.EqualTo(BanType.Pacifism));
            Assert.That(SComp<PacifiedComponent>(_body).DisallowAllCombat, Is.False);
            Assert.That(SComp<PacifiedComponent>(_body).DisallowDisarm, Is.False);
            Assert.That(SComp<PunishmentRestrictionComponent>(_body).HardRestricted, Is.False);
        });
        await Pardon(ordinary);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<PunishmentRestrictionComponent>(_body), Is.False);
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.True);
            Assert.That(SHasComp<DisarmProneComponent>(_body), Is.True);
            Assert.That(SHasComp<AntagImmuneComponent>(_body), Is.True);
        });
    }

    [Test]
    public async Task RemovedPunishmentEffectsAreRestoredByEvents()
    {
        var ban = await CreateBan(BanType.HardPacifism);
        foreach (var deferred in new[] { false, true })
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await Server.WaitPost(() =>
            {
                if (deferred)
                {
                    SEntMan.RemoveComponentDeferred<PacifiedComponent>(_body);
                    SEntMan.RemoveComponentDeferred<DisarmProneComponent>(_body);
                }
                else
                {
                    SRemComp<PacifiedComponent>(_body);
                    SRemComp<DisarmProneComponent>(_body);
                }
            });
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() => AssertHardRestrictions(_body));
        }
        await Pardon(ban);
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.False);
            Assert.That(SHasComp<DisarmProneComponent>(_body), Is.False);
        });
    }

    [Test]
    public async Task DisarmProneChanceFixWorks()
    {
        await Server.WaitAssertion(() =>
        {
            var melee = SEntMan.System<SharedMeleeWeaponSystem>();
            var combat = SEntMan.System<SharedCombatModeSystem>();
            foreach (var proneAttacker in new[] { false, true })
            {
                var attacker = SpawnOnMap("MobHuman");
                var target = SpawnOnMap("MobHuman");
                var probe = SEnsureComp<PunishmentDisarmProbeComponent>(target);
                SEnsureComp<DisarmProneComponent>(proneAttacker ? attacker : target);
                combat.SetInCombatMode(attacker, true);
                Assert.That(melee.TryGetWeapon(attacker, out var weapon, out var component), Is.True);
                Assert.That(melee.AttemptDisarmAttack(attacker, weapon, component!, target), Is.True);
                Assert.That(probe.Chance, Is.EqualTo(proneAttacker ? 0f : 1f),
                    "Observe the probability emitted by the real melee attack path.");
            }
        });
    }

    [Test]
    public async Task BanListNotesAndWebhookSupportNewBanTypes()
    {
        var db = Server.Resolve<IServerDbManager>();
        var created = new List<BanDef>();
        await RunServerTask(() => db.UpdateBanExemption(ServerSession!.UserId, ServerBanExemptFlags.All));
        foreach (var type in new[] { BanType.DClass, BanType.Pacifism, BanType.HardPacifism })
        {
            var ban = await CreateBan(type);
            created.Add(ban);
            Assert.That(ban.ExemptFlags, Is.EqualTo(ServerBanExemptFlags.None));
            Assert.That(ban.Roles, Is.Null);
            var stored = await db.GetBansAsync(null, ServerSession!.UserId, null, null, false, type);
            Assert.That(stored.Any(record => record.Id == ban.Id), Is.True, "Server exemptions must not bypass punishments.");
            var record = (await db.GetBanAsNoteAsync(ban.Id!.Value))!;
            var expected = type switch
            {
                BanType.DClass => NoteType.DClassBan,
                BanType.Pacifism => NoteType.PacifismBan,
                BanType.HardPacifism => NoteType.HardPacifismBan,
                _ => throw new ArgumentOutOfRangeException(),
            };
            await Server.WaitAssertion(() => Assert.That(record.ToShared().NoteType, Is.EqualTo(expected)));
        }

        var consolidated = await db.GetPunishmentBansAsync(null, ServerSession!.UserId, null, null);
        await Server.WaitAssertion(() => Assert.That(consolidated.Select(ban => ban.Id),
            Is.EquivalentTo(created.Select(ban => ban.Id)), "One identity lookup must return all three punishment types."));

        BanListEui? list = null;
        await Server.WaitPost(() =>
        {
            Server.Resolve<IAdminManager>().PromoteHost(ServerSession!);
            list = new BanListEui();
            Server.Resolve<EuiManager>().OpenEui(list, ServerSession!);
        });
        await RunServerTask(() => list!.ChangeBanListPlayer(ServerSession!.UserId.UserId));
        await Server.WaitAssertion(() =>
        {
            var state = (BanListEuiState)list!.GetNewState();
            Assert.That(state.PunishmentBans.Select(ban => ban.Type), Is.EquivalentTo(created.Select(ban => ban.Type)));
            Assert.That(state.Bans, Is.Empty);
            Assert.That(state.RoleBans, Is.Empty);
            list.Close();

            var loc = Server.Resolve<ILocalizationManager>();
            var previous = loc.DefaultCulture!;
            try
            {
                foreach (var culture in new[] { "en-US", "ru-RU" })
                {
                    loc.SetCulture(CultureInfo.GetCultureInfo(culture));
                    foreach (var ban in created)
                    {
                        var (title, description) = BanWebhookSystem.GetBanLocalizationKeys(ban.Type);
                        Assert.That(loc.GetString(title), Is.Not.EqualTo(title));
                        var text = loc.GetString(description, ("player", "Player"), ("admin", "Admin"),
                            ("expiration", "Never"), ("severity", "Minor"), ("reason", "Regression reason"));
                        Assert.That(text, Does.Contain("Regression reason"));
                    }
                }
            }
            finally
            {
                loc.SetCulture(previous);
            }
        });

        await Client.WaitAssertion(() =>
        {
            var popup = new Content.Client.Administration.UI.BanList.BanListIdsPopup("1", "*Hidden*", "*Hidden*", null);
            popup.Open();
            var openedParent = popup.Parent;
            popup.Close();
            Assert.That(openedParent, Is.Not.Null);
            Assert.That(popup.Parent, Is.Null);
        });

        var roleBan = new BanDef(null, BanType.Role, [ServerSession!.UserId], [], [], DateTimeOffset.UtcNow,
            null, [], TimeSpan.Zero, "Role ban include regression", NoteSeverity.Minor, null, null,
            roles: ImmutableArray.Create(new BanRoleDef(BanManager.DbTypeJob, "Passenger")));
        var storedRoleBan = await db.AddBanAsync(roleBan);
        var restoredRoleBan = (await db.GetBanAsync(storedRoleBan.Id!.Value))!;
        var punishmentsOnly = await db.GetPunishmentBansAsync(null, ServerSession.UserId, null, null);
        Assert.That(punishmentsOnly.Select(ban => ban.Id), Does.Not.Contain(storedRoleBan.Id));
        Assert.That(restoredRoleBan.Roles!.Value, Is.EquivalentTo(roleBan.Roles!.Value),
            "Lookup by ID must retain role relations when the ban type was not known in advance.");
    }

    private async Task<(EntityUid Beacon, EntityUid Peaceful)> SpawnGhostRoles()
    {
        EntityUid beacon = default;
        EntityUid peaceful = default;
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(TraumaCVars.SlowReinforcementDelay, 0f);
            beacon = SpawnOnMap("ReinforcementBeaconDClass");
            peaceful = SpawnOnMap("MobHamster");
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<GhostRoleComponent>(beacon).RestrictedDClassOnly, Is.True);
            Assert.That(SProtoMan.Index(DClassReinforcementListing).ProductEntity?.Id,
                Is.EqualTo("ReinforcementBeaconDClass"));
            Assert.That(SHasComp<GhostRoleComponent>(peaceful), Is.True);
        });
        return (beacon, peaceful);
    }

    private async Task AssertOrdinaryGhostRoleVisibility()
    {
        var (beacon, peaceful) = await SpawnGhostRoles();
        await Server.WaitAssertion(() =>
        {
            var roles = SEntMan.System<GhostRoleSystem>();
            var id = SComp<GhostRoleComponent>(beacon).Identifier;
            var available = roles.GetGhostRolesInfo(ServerSession!).Select(role => role.Identifier);
            Assert.That(available, Does.Not.Contain(id));
            Assert.That(available, Does.Contain(SComp<GhostRoleComponent>(peaceful).Identifier));
            var observer = SpawnOnMap("MobObserver");
            Server.PlayerMan.SetAttachedEntity(ServerSession!, observer);
            roles.Request(ServerSession!, id);
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(observer));
            Server.PlayerMan.SetAttachedEntity(ServerSession, _body);
        });
    }

    private async Task AssertDClassGhostRoleAccess()
    {
        var (beacon, peaceful) = await SpawnGhostRoles();
        await Server.WaitAssertion(() =>
        {
            var roles = SEntMan.System<GhostRoleSystem>();
            var allowedId = SComp<GhostRoleComponent>(beacon).Identifier;
            var observer = SpawnOnMap("MobObserver");
            Server.PlayerMan.SetAttachedEntity(ServerSession!, observer);
            var available = roles.GetGhostRolesInfo(ServerSession!);
            Assert.That(available.Select(role => role.Identifier), Is.EquivalentTo(new[] { allowedId }));
            roles.Request(ServerSession!, SComp<GhostRoleComponent>(peaceful).Identifier);
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(observer));
            roles.Request(ServerSession!, allowedId);
            Assert.That(ServerSession.AttachedEntity, Is.Not.Null.And.Not.EqualTo(observer));
            _body = ServerSession.AttachedEntity!.Value;
            AssertHardRestrictions(_body);
        });
    }

    private async Task Pardon(BanDef ban)
    {
        await Server.WaitPost(() => Server.Resolve<IServerConsoleHost>().ExecuteCommand($"pardon {ban.Id}"));
        for (var tick = 0; tick < 200; tick++)
        {
            await Pair.RunTicksSync(1);
            var pardoned = false;
            await Server.WaitPost(() => pardoned = Bans.GetHighestActivePunishmentBan(ServerSession!)?.Id != ban.Id);
            if (pardoned)
                return;
        }
        Assert.Fail("Pardon did not refresh the active punishment cache.");
    }
}
