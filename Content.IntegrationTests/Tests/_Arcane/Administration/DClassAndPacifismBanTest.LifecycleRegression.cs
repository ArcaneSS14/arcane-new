#nullable enable
extern alias GoobServer;

using System.Linq;
using Content.Arcane.Server.Discord;
using Content.Client.Players.PlayTimeTracking;
using GoobServer::Content.Goobstation.Server.Possession;
using Content.Goobstation.Shared.Possession;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Notes;
using Content.Server.Cloning;
using Content.Server.Database;
using Content.Server.Ghost.Roles;
using Content.Server.Mind;
using Content.Server.Zombies;
using Content.Shared._Arcane.Administration;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Administration.Components;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.CombatMode;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Zombies;
using Moq;
using Robust.Shared.IoC;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [TestPrototypes]
    private const string FeedingTestPrototype = """
- type: entity
  parent: FoodBurgerPlain
  id: PunishmentFeedingTestBurger
  components:
  - type: Edible
    forceFeedDelay: 10
    transferAmount: 1
""";

    [Test]
    public async Task WebhookPayloadUsesPublicReasonAndFallsBack()
    {
        foreach (var reason in new string?[] { "Public-safe webhook reason", null, " \t" })
        {
            var ban = await CreateBan(BanType.HardPacifism, webhookReason: reason);
            Content.Server.Discord.WebhookPayload? payload = null;
            await RunServerTask(async () => payload = await SEntMan.System<BanWebhookSystem>().CreatePayloadAsync(ban));
            await Server.WaitAssertion(() =>
            {
                Assert.That(ban.WebhookReason, Is.EqualTo(reason), "The creation event must retain the transient public reason.");
                var description = payload!.Value.Embeds!.Single().Description;
                Assert.That(description, Does.Not.Contain("``"), "The empty moderator fallback must not add another pair of backticks.");
                Assert.That(description, Does.Contain(string.IsNullOrWhiteSpace(reason) ? ban.Reason : reason));
                if (!string.IsNullOrWhiteSpace(reason))
                    Assert.That(description, Does.Not.Contain(ban.Reason));
            });
            await Pardon(ban);
        }
    }

    [Test]
    public async Task ExpirationRefreshesCurrentBodyClientAndGhostRoleCount()
    {
        await Client.WaitPost(() => CEntMan.System<PunishmentDisarmProbeSystem>().LastGhostRoleCount = null);
        var (_, peaceful) = await SpawnGhostRoles();
        await Server.WaitPost(() => SEntMan.DeleteEntity(peaceful));
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var roles = SEntMan.System<GhostRoleSystem>();
            Assert.That(roles.GetGhostRoleCount(), Is.EqualTo(1));
            Assert.That(roles.GetGhostRoleCount(ServerSession!), Is.Zero);
        });
        await Client.WaitAssertion(() => Assert.That(CEntMan.System<PunishmentDisarmProbeSystem>().LastGhostRoleCount, Is.Zero));

        var pacifism = await CreateBan(BanType.Pacifism, minutes: 15);
        var hard = await CreateBan(BanType.HardPacifism, minutes: 10);
        var dclass = await CreateBan(BanType.DClass, minutes: 5);
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            AssertHardRestrictions(_body);
            Assert.That(Bans.NextPunishmentExpiration, Is.EqualTo(dclass.ExpirationTime));
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.Resolve<JobRequirementsManager>().IsDClassRestricted, Is.True);
            Assert.That(CEntMan.System<PunishmentDisarmProbeSystem>().LastGhostRoleCount, Is.EqualTo(1));
        });

        await Server.WaitPost(() => Bans.ExpirePunishmentBans(dclass.ExpirationTime!.Value));
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(_body));
            AssertHardRestrictions(_body);
            Assert.That(SComp<PunishmentRestrictionComponent>(_body).DClassRestricted, Is.False);
            Assert.That(Bans.NextPunishmentExpiration, Is.EqualTo(hard.ExpirationTime));
        });
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.Resolve<JobRequirementsManager>().IsDClassRestricted, Is.False);
            Assert.That(CEntMan.System<PunishmentDisarmProbeSystem>().LastGhostRoleCount, Is.Zero);
        });

        await Server.WaitPost(() => Bans.ExpirePunishmentBans(hard.ExpirationTime!.Value));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<PunishmentRestrictionComponent>(_body).HardRestricted, Is.False);
            Assert.That(SComp<PacifiedComponent>(_body).DisallowAllCombat, Is.False);
            Assert.That(SHasComp<DisarmProneComponent>(_body), Is.False);
            Assert.That(Bans.NextPunishmentExpiration, Is.EqualTo(pacifism.ExpirationTime));
        });
        await Server.WaitPost(() => Bans.ExpirePunishmentBans(pacifism.ExpirationTime!.Value));
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(_body));
            Assert.That(SHasComp<PunishmentRestrictionComponent>(_body), Is.False);
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.False);
            Assert.That(Bans.NextPunishmentExpiration, Is.Null);
        });
    }

    [Test]
    public async Task EditingBanExpiryRefreshesCacheAndCanReactivateExpiredBan()
    {
        var ban = await CreateBan(BanType.HardPacifism, minutes: 10);
        var extended = ban.ExpirationTime!.Value.AddMinutes(10);
        await Server.WaitPost(() => Server.Resolve<IAdminManager>().PromoteHost(ServerSession!));
        var notes = Server.Resolve<IAdminNotesManager>();
        await RunServerTask(() => notes.ModifyAdminRemark(ban.Id!.Value, NoteType.ServerBan,
            ServerSession!, "Wrong note type", NoteSeverity.Minor, false, DateTime.UtcNow.AddMinutes(-1)));
        Assert.That((await Server.Resolve<IServerDbManager>().GetBanAsync(ban.Id!.Value))!.Reason, Is.EqualTo(ban.Reason));
        await RunServerTask(() => notes.ModifyAdminRemark(ban.Id!.Value, NoteType.HardPacifismBan,
            ServerSession!, "Extended punishment", NoteSeverity.Minor, false, extended.UtcDateTime));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bans.GetHighestActivePunishmentBan(ServerSession!)!.ExpirationTime, Is.EqualTo(extended));
            Assert.That(Bans.NextPunishmentExpiration, Is.EqualTo(extended));
            Bans.ExpirePunishmentBans(ban.ExpirationTime.Value);
            AssertHardRestrictions(_body);
        });

        var db = Server.Resolve<IServerDbManager>();
        var manager = (BanManager) Bans;

        async Task WithDatabase(IServerDbManager database, Func<Task> action)
        {
            try
            {
                await Server.WaitPost(() =>
                {
                    var dependencies = IDependencyCollection.CreateFrom(IoCManager.Instance!);
                    dependencies.RegisterInstance<IServerDbManager>(database);
                    dependencies.BuildGraph();
                    dependencies.InjectDependencies(manager, oneOff: true);
                });
                await action();
            }
            finally
            {
                await Server.WaitPost(() => IoCManager.Instance!.InjectDependencies(manager, oneOff: true));
            }
        }

        Mock<IServerDbManager> EditDatabase(int id)
        {
            var database = new Mock<IServerDbManager>();
            database.Setup(value => value.EditBan(id, It.IsAny<string>(), It.IsAny<NoteSeverity>(),
                    It.IsAny<DateTimeOffset?>(), It.IsAny<Guid>(), It.IsAny<DateTimeOffset>()))
                .Returns((int banId, string reason, NoteSeverity severity, DateTimeOffset? expiration, Guid admin, DateTimeOffset editedAt) =>
                    db.EditBan(banId, reason, severity, expiration, admin, editedAt));
            return database;
        }

        var current = await db.GetBanAsync(ban.Id!.Value);
        var database = EditDatabase(ban.Id.Value);
        database.SetupSequence(value => value.GetBanAsync(ban.Id.Value))
            .ReturnsAsync(current)
            .ThrowsAsync(new InvalidOperationException("Post-commit read unavailable"));
        await WithDatabase(database.Object, () =>
            RunServerTask(() => notes.ModifyAdminRemark(ban.Id!.Value, NoteType.HardPacifismBan,
                ServerSession!, "Expired punishment", NoteSeverity.Minor, false, DateTime.UtcNow.AddMinutes(-1))));
        database.Verify(value => value.GetBanAsync(ban.Id.Value), Times.Exactly(2));
        Assert.That((await db.GetBanAsync(ban.Id.Value))!.ExpirationTime, Is.LessThan(DateTimeOffset.UtcNow));

        await Server.WaitAssertion(() =>
        {
            Assert.That(Bans.IsHardPacifismBanned(ServerSession!), Is.False);
            Assert.That(SHasComp<PunishmentRestrictionComponent>(_body), Is.False);
            Assert.That(Bans.NextPunishmentExpiration, Is.Null);
        });

        await RunServerTask(() => notes.ModifyAdminRemark(ban.Id!.Value, NoteType.HardPacifismBan,
            ServerSession!, "Reactivated punishment", NoteSeverity.Minor, false, extended.UtcDateTime));
        await Server.WaitAssertion(() =>
        {
            AssertHardRestrictions(_body);
            Assert.That(Bans.NextPunishmentExpiration, Is.EqualTo(extended));
        });

        foreach (var localPardon in new[] { true, false })
        {
            if (!localPardon)
                ban = await CreateBan(BanType.HardPacifism, minutes: 10);

            var id = ban.Id!.Value;
            var reads = 0;
            database = EditDatabase(id);
            database.Setup(value => value.GetBanAsync(id)).Returns(async () =>
            {
                var snapshot = await db.GetBanAsync(id);
                if (++reads == 1)
                    return snapshot;

                // The edit is committed. A second moderator pardons before the refresh returns.
                var unban = new UnbanDef(id, ServerSession!.UserId, DateTimeOffset.UtcNow);
                await db.AddUnbanAsync(unban);
                if (localPardon)
                {
                    Bans.OnPunishmentBanPardoned(snapshot!, unban);
                    return snapshot; // The in-flight read did not see the local pardon.
                }

                // An external writer sends no local callback; only the refresh sees the unban.
                return await db.GetBanAsync(id);
            });
            await WithDatabase(database.Object, () =>
                RunServerTask(() => notes.ModifyAdminRemark(id, NoteType.HardPacifismBan,
                    ServerSession!, "Concurrent pardon", NoteSeverity.Minor, false, extended.UtcDateTime)));
            await Server.WaitAssertion(() =>
            {
                Assert.That(Bans.IsHardPacifismBanned(ServerSession!), Is.False);
                Assert.That(SHasComp<PunishmentRestrictionComponent>(_body), Is.False);
                Assert.That(Bans.NextPunishmentExpiration, Is.Null);
            });
            Assert.That((await db.GetBanAsync(id))!.Unban, Is.Not.Null);
            database.Verify(value => value.GetBanAsync(id), Times.Exactly(2));
        }
    }

    [Test]
    public async Task PunishmentDuringFeedingPreventsDoAfterConsumption()
    {
        EntityUid food = default;
        EntityUid other = default;
        FixedPoint2 before = default;
        TimeSpan delay = default;
        await Server.WaitAssertion(() =>
        {
            food = SpawnOnMap("PunishmentFeedingTestBurger");
            other = SpawnOnMap("MobHuman");
            Assert.That(Hands.TryPickup(_body, food), Is.True);
            delay = SComp<EdibleComponent>(food).ForceFeedDelay;
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(food, "food", out var solution), Is.True);
            before = solution!.Value.Comp.Solution.Volume;
            Assert.That(SEntMan.System<IngestionSystem>().TryIngest(_body, other, food), Is.True);
            Assert.That(SComp<DoAfterComponent>(_body).DoAfters.Count, Is.GreaterThan(0));
        });
        var ban = await CreateBan(BanType.HardPacifism);
        await Pair.RunSeconds((float)delay.TotalSeconds + 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(food), Is.True);
            Assert.That(SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(food, "food", out var solution), Is.True);
            Assert.That(solution!.Value.Comp.Solution.Volume, Is.EqualTo(before));
        });
        await Pardon(ban);
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<IngestionSystem>().TryIngest(_body, other, food), Is.True));
        await Pair.RunSeconds((float)delay.TotalSeconds + 1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<SharedSolutionContainerSystem>().TryGetSolution(food, "food", out var solution), Is.True);
            Assert.That(solution!.Value.Comp.Solution.Volume, Is.LessThan(before));
        });
    }

    [Test]
    public async Task CloningCopiesBodyPacifismRatherThanTheSessionBan()
    {
        var ban = await CreateBan(BanType.HardPacifism);
        EntityUid clone = default;
        await Server.WaitAssertion(() =>
        {
            var cloning = SEntMan.System<CloningSystem>();
            var coords = SEntMan.System<SharedTransformSystem>().GetMapCoordinates(_body);
            Assert.That(cloning.TryCloning(_body, coords, "CloningPod", out var result), Is.True);
            clone = result!.Value;
            Assert.That(SHasComp<PacifiedComponent>(clone), Is.False, "A new body must not inherit the donor's punishment.");

            var minds = SEntMan.System<MindSystem>();
            Assert.That(minds.TryGetMind(_body, out var mind, out _), Is.True);
            minds.TransferTo(mind, clone);
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(clone));
            AssertHardRestrictions(clone);
        });
        await Pardon(ban);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<PacifiedComponent>(clone), Is.False, "Pardon must release the new body.");

            var cloning = SEntMan.System<CloningSystem>();
#pragma warning disable CS0618
            var status = SEntMan.System<Content.Shared.StatusEffect.StatusEffectsSystem>();
            Assert.That(status.TryAddStatusEffect<PacifiedComponent>(_body, "Pacified", TimeSpan.FromMinutes(1), true), Is.True);
            cloning.CloneComponents(_body, clone, "TraitsMental");
            Assert.That(SHasComp<PacifiedComponent>(clone), Is.False, "Pax is not an inherited trait.");
            Assert.That(status.TryRemoveStatusEffect(_body, "Pacified"), Is.True);
#pragma warning restore CS0618
            SEnsureComp<PacifiedComponent>(_body);
            cloning.CloneComponents(_body, clone, "TraitsMental");
            Assert.That(SHasComp<PacifiedComponent>(clone), Is.True, "The same preset must still copy an actual pacifist trait.");
        });
    }

    [Test]
    public async Task ZombieCureDoesNotRestorePardonedPacifism()
    {
        var ban = await CreateBan(BanType.Pacifism);
        await Server.WaitPost(() => SEntMan.System<ZombieSystem>().ZombifyEntity(_body));
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<ZombieComponent>(_body), Is.True);
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.True, "The active session ban must still apply.");
#pragma warning disable CS0618
            Assert.That(SEntMan.System<Content.Shared.StatusEffect.StatusEffectsSystem>()
                .TryAddStatusEffect<PacifiedComponent>(_body, "Pacified", TimeSpan.FromMinutes(1), true), Is.True);
#pragma warning restore CS0618
        });
        await Pardon(ban);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.True, "Pax outlives the pardon.");
#pragma warning disable CS0618
            Assert.That(SEntMan.System<Content.Shared.StatusEffect.StatusEffectsSystem>()
                .TryRemoveStatusEffect(_body, "Pacified"), Is.True);
#pragma warning restore CS0618
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.False);
            StartZombieCure();
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<ZombieComponent>(_body), Is.False, "Ambuzol must actually cure the zombie.");
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.False, "The cure must not reinstate the pardoned ban.");
        });
    }

    [Test]
    public async Task PossessionRetainsItsOwnPacificationWhenVictimDetaches()
    {
        var ban = await CreateBan(BanType.Pacifism);
        EntityUid possessor = default;
        await Server.WaitAssertion(() =>
        {
            possessor = SpawnOnMap("MobHuman");
            var minds = SEntMan.System<MindSystem>();
            minds.TransferTo(minds.CreateMind(null), possessor);
            Assert.That(SEntMan.System<PossessionSystem>().TryPossessTarget(_body, possessor, TimeSpan.FromMinutes(1),
                pacifyPossessed: true, polymorphPossessor: false), Is.True);
            Assert.That(ServerSession!.AttachedEntity, Is.Not.Null.And.Not.EqualTo(_body));
            Assert.That(SHasComp<PunishmentRestrictionComponent>(_body), Is.False);
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.True, "The unbanned possessor must remain pacified.");
        });
        await Pardon(ban);
        await Server.WaitAssertion(() =>
        {
            SRemComp<PossessedComponent>(_body);
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(_body));
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.False, "Neither source remains after release.");

            SEnsureComp<PacifiedComponent>(_body);
            Assert.That(SEntMan.System<PossessionSystem>().TryPossessTarget(_body, possessor, TimeSpan.FromMinutes(1),
                pacifyPossessed: true, polymorphPossessor: false), Is.True);
            SEntMan.System<ZombieSystem>().ZombifyEntity(_body);
            Assert.That(SHasComp<ZombieComponent>(_body), Is.True);
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.True, "Possession still applies while the body trait is suspended.");
            SRemComp<PossessedComponent>(_body);
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.False, "The suspended body trait must wait for a cure.");
            StartZombieCure();
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SHasComp<ZombieComponent>(_body), Is.False);
            Assert.That(SHasComp<PacifiedComponent>(_body), Is.True, "Cure restores the original body trait, not possession.");
        });
    }

    private void StartZombieCure()
    {
        var solutions = SEntMan.System<SharedSolutionContainerSystem>();
        Assert.That(solutions.TryGetSolution(_body, SComp<BloodstreamComponent>(_body).BloodSolutionName, out var blood), Is.True);
        solutions.SplitSolution(blood!.Value, 10);
        Assert.That(solutions.TryAddReagent(blood.Value, "Ambuzol", 10), Is.True);
        SEntMan.System<MobStateSystem>().ChangeMobState(_body, MobState.Critical);
    }

    [Test]
    public async Task PardonPreservesPaxUntilItsOwnStatusEnds()
    {
        foreach (var type in new[] { BanType.Pacifism, BanType.HardPacifism })
        {
            await Pair.RunUntilSynced();
            // CanDisarm is local state: model an independent shared effect on both sides.
            await Client.WaitPost(() =>
            {
                var body = Client.Session!.AttachedEntity!.Value;
                var combat = CEntMan.GetComponent<CombatModeComponent>(body);
                CEntMan.System<SharedCombatModeSystem>().SetCanDisarm(body, false, combat);
                CEntMan.System<SharedActionsSystem>().SetEnabled(combat.CombatToggleActionEntity, false);
            });
            await Server.WaitPost(() =>
            {
                var combat = SComp<CombatModeComponent>(_body);
                SEntMan.System<SharedCombatModeSystem>().SetCanDisarm(_body, false, combat);
                SEntMan.System<SharedActionsSystem>().SetEnabled(combat.CombatToggleActionEntity, false);
            });
            var ban = await CreateBan(type);
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<PacifiedComponent>(Client.Session!.AttachedEntity), Is.True));
            await Server.WaitAssertion(() =>
            {
                // Use the same legacy status API and key as Pax's GenericStatusEffect.
#pragma warning disable CS0618
                Assert.That(SEntMan.System<Content.Shared.StatusEffect.StatusEffectsSystem>()
                    .TryAddStatusEffect(_body, "Pacified", TimeSpan.FromMinutes(1), true, "Pacified"), Is.True);
#pragma warning restore CS0618
            });
            await Pardon(ban);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SHasComp<PunishmentRestrictionComponent>(_body), Is.False);
                Assert.That(SHasComp<PacifiedComponent>(_body), Is.True);
                Assert.That(SComp<CombatModeComponent>(_body).CanDisarm, Is.False);
                Assert.That(SComp<ActionComponent>(SComp<CombatModeComponent>(_body).CombatToggleActionEntity!.Value).Enabled, Is.False);
#pragma warning disable CS0618
                Assert.That(SEntMan.System<Content.Shared.StatusEffect.StatusEffectsSystem>()
                    .TryRemoveStatusEffect(_body, "Pacified"), Is.True);
#pragma warning restore CS0618
            });
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SHasComp<PacifiedComponent>(_body), Is.False);
                Assert.That(SComp<CombatModeComponent>(_body).CanDisarm, Is.False);
                Assert.That(SComp<ActionComponent>(SComp<CombatModeComponent>(_body).CombatToggleActionEntity!.Value).Enabled, Is.False);
            });
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var body = Client.Session!.AttachedEntity!.Value;
                var combat = CEntMan.GetComponent<CombatModeComponent>(body);
                Assert.That(combat.CanDisarm, Is.False);
                Assert.That(CEntMan.GetComponent<ActionComponent>(combat.CombatToggleActionEntity!.Value).Enabled, Is.False);
            });
        }
    }
}
