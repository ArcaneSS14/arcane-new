#nullable enable
using System.Linq;
using Content.Arcane.Server.Discord;
using Content.Client.Players.PlayTimeTracking;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Notes;
using Content.Server.Database;
using Content.Server.Ghost.Roles;
using Content.Shared._Arcane.Administration;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Administration.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.CombatMode;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;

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
        await RunServerTask(() => notes.ModifyAdminRemark(ban.Id!.Value, NoteType.HardPacifismBan,
            ServerSession!, "Extended punishment", NoteSeverity.Minor, false, extended.UtcDateTime));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bans.GetHighestActivePunishmentBan(ServerSession!)!.ExpirationTime, Is.EqualTo(extended));
            Assert.That(Bans.NextPunishmentExpiration, Is.EqualTo(extended));
            Bans.ExpirePunishmentBans(ban.ExpirationTime.Value);
            AssertHardRestrictions(_body);
        });

        await RunServerTask(() => notes.ModifyAdminRemark(ban.Id!.Value, NoteType.HardPacifismBan,
            ServerSession!, "Expired punishment", NoteSeverity.Minor, false, DateTime.UtcNow.AddMinutes(-1)));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Bans.IsHardPacifismBanned(ServerSession!), Is.False);
            Assert.That(SHasComp<PunishmentRestrictionComponent>(_body), Is.False);
            Assert.That(Bans.NextPunishmentExpiration, Is.Null);
        });

        var db = Server.Resolve<IServerDbManager>();
        await RunServerTask(() => db.EditBan(ban.Id!.Value, "Reactivated punishment", NoteSeverity.Minor,
            extended, ServerSession!.UserId.UserId, DateTimeOffset.UtcNow));
        await RunServerTask(() => Bans.OnBanEditedAsync(ban.Id!.Value));
        await Server.WaitAssertion(() =>
        {
            AssertHardRestrictions(_body);
            Assert.That(Bans.NextPunishmentExpiration, Is.EqualTo(extended));
        });
        await Pardon(ban);
    }

    [Test]
    public async Task PullingAMobWhileHoldingFoodRemainsAvailable()
    {
        await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            var food = SpawnOnMap("FoodBurgerPlain");
            var other = SpawnOnMap("MobHuman");
            Assert.That(Hands.TryPickup(_body, food), Is.True);
            var pulling = SEntMan.System<PullingSystem>();
            Assert.That(pulling.TryStartPull(_body, other), Is.True);
            Assert.That(pulling.TryStopPull(other, SComp<PullableComponent>(other), _body, ignoreGrab: true), Is.True);
            Assert.That(SEntMan.System<IngestionSystem>().TryIngest(_body, other, food), Is.False);
        });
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
