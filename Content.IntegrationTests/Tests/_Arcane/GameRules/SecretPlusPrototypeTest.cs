using System.Linq;
using Content.Arcane.Server.GameRules.SecretPlus;
using Content.Goobstation.Server.StationEvents.Components;
using Content.Server.GameTicking;
using Content.Server.StationEvents.Components;
using Content.Shared.Antag.Components;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Prototypes;
using Content.Trauma.Shared.BloodCult.Gamerule;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.GameRules;

[TestFixture]
[Category("GameRuleTests")]
public sealed class SecretPlusPrototypeTest
{
    private const string HiddenPresetFixture = "SecretPlusTestHiddenPreset";

    [TestPrototypes]
    private const string HiddenPresetPrototype = $"""
        - type: gamePreset
          id: {HiddenPresetFixture}
          name: secret-title
          description: secret-description
          secretTarget: Greenshift
        """;

    [Test]
    public async Task ConfiguredSecretPlusRulesHaveResolvableCosts()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var factory = server.ResolveDependency<IComponentFactory>();
        var tables = server.System<EntityTableSystem>();

        await server.WaitAssertion(() =>
        {
            var standaloneCult = prototypes.Index(new EntProtoId("BloodCult"));
            Assert.That(standaloneCult.TryComp<BloodCultRuleComponent>(out var standaloneCultRule, factory), Is.True);
            Assert.That(standaloneCultRule!.EndRoundOnCultDefeat, Is.True);

            var verifiedCosts = new HashSet<(string Profile, EntProtoId Rule)>();
            var configuredRules = prototypes.EnumeratePrototypes<GamePresetPrototype>()
                .SelectMany(preset => preset.Rules)
                .Distinct();
            var schedulerCount = 0;
            foreach (var id in configuredRules)
            {
                if (!prototypes.TryIndex(id, out var entity) ||
                    !entity.TryComp<SecretPlusComponent>(out var scheduler, factory))
                    continue;

                schedulerCount++;
                Assert.That(entity.TryComp<SelectedGameRulesComponent>(out var table, factory), Is.True, $"{id}: station event table");
                Assert.That(scheduler!.EventIntervalMin, Is.GreaterThan(TimeSpan.Zero), $"{id}: positive interval");
                Assert.That(scheduler.EventIntervalMax, Is.GreaterThanOrEqualTo(scheduler.EventIntervalMin), $"{id}: bounded interval");

                var profile = prototypes.Index(scheduler.ChaosProfile);
                var midround = tables.ListSpawns(table!.ScheduledGameRules).Select(entry => entry.spawn).Distinct().ToArray();
                Assert.That(midround, Is.Not.Empty, $"{id}: at least one station event");
                foreach (var candidate in midround)
                {
                    Assert.That(prototypes.Index(candidate).HasComp<StationEventComponent>(factory), Is.True, $"{candidate}: station event component");
                    CheckCost(candidate, profile);
                }

                CheckWeights(prototypes.Index(scheduler.PrimaryAntagsWeightTable).Weights, profile);
                CheckWeights(prototypes.Index(scheduler.RoundStartAntagsWeightTable).Weights, profile);
            }
            Assert.That(schedulerCount, Is.Positive, "At least one configured Secret+ scheduler must be checked.");

            void CheckWeights(Dictionary<string, float> weights, SecretPlusChaosPrototype profile)
            {
                Assert.That(weights, Is.Not.Empty);
                foreach (var (id, weight) in weights)
                {
                    Assert.That(weight > 0f && float.IsFinite(weight), Is.True, $"{id}: positive finite weight");
                    CheckCost(new EntProtoId(id), profile);
                }
            }

            void CheckCost(EntProtoId id, SecretPlusChaosPrototype profile)
            {
                if (!verifiedCosts.Add((profile.ID, id)))
                    return;

                var rule = prototypes.Index(id);
                Assert.That(rule.Abstract, Is.False, $"{id}: spawnable rule");
                Assert.That(rule.HasComp<GameRuleComponent>(factory), Is.True, $"{id}: game rule component");
                if (rule.TryComp<BloodCultRuleComponent>(out var mixedCult, factory))
                    Assert.That(mixedCult!.EndRoundOnCultDefeat, Is.False, $"{id}: a mixed cult defeat must not end the round");

                if (!profile.AntagScores.TryGetValue(id, out var scores))
                {
                    Assert.That(profile.RuleScores.TryGetValue(id, out var score) && float.IsFinite(score), Is.True, $"{id}: chaos cost");
                    return;
                }

                Assert.That(scores, Is.Not.Empty, $"{id}: role costs");
                Assert.That(rule.TryComp<AntagSelectionComponent>(out var selection, factory), Is.True, $"{id}: antag selection");
                Assert.That(scores.Keys, Is.EquivalentTo(selection!.Antags.Select(selector => selector.Proto).Distinct()),
                    $"{id}: every selectable role must have a chaos cost");
                foreach (var (role, score) in scores)
                    Assert.That(float.IsFinite(score), Is.True, $"{id}/{role}: finite chaos cost");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TwoCompletedCalmShiftsAndHighPopulationUnlockHighTogether()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true, Dirty = true });
        var server = pair.Server;
        var ticker = server.System<ServerGameTicker>();
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var calm = prototypes.Index(new ProtoId<GamePresetPrototype>("TheGhost"));
        var light = prototypes.Index(new ProtoId<GamePresetPrototype>("SecretPlusLow"));
        var medium = prototypes.Index(new ProtoId<GamePresetPrototype>("SecretPlusMid"));
        var secret = prototypes.Index(new ProtoId<GamePresetPrototype>("Secret"));
        var high = prototypes.Index(new ProtoId<GamePresetPrototype>("SecretPlusHigh"));
        await server.WaitAssertion(() =>
        {
            foreach (var mode in new[] { secret, medium })
            {
                Assert.That(ticker.CanStartSecretPlusPreset(mode, 39), Is.False);
                Assert.That(ticker.CanStartSecretPlusPreset(mode, 40), Is.True);
            }

            ticker.RestartRound();
            Assert.That(ticker.CanStartSecretPlusPreset(high, 100), Is.False);
            for (var completed = 1; completed <= 2; completed++)
            {
                ticker.SetGamePreset(calm, resetDelay: 1);
                ticker.StartRound(force: true);
                Assert.That(ticker.CurrentPreset, Is.SameAs(calm));
                ticker.EndRound();
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
                ticker.RestartRound();
                // Re-running a vote or aborting a lobby cannot advance or erase the history.
                ticker.RestartRound();
                Assert.That(ticker.CanStartSecretPlusPreset(high, 69), Is.False);
                Assert.That(ticker.CanStartSecretPlusPreset(high, 70), Is.EqualTo(completed == 2));
                Assert.That(ticker.CanStartSecretPlusPreset(calm, 1), Is.EqualTo(completed < 2));
                Assert.That(ticker.CanStartSecretPlusPreset(light, 1), Is.True);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HiddenPresetsKeepThePublicPresetAfterPreloadAndRoundStart()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { InLobby = true });
        var server = pair.Server;
        var prototypes = server.ResolveDependency<IPrototypeManager>();
        var ticker = server.System<ServerGameTicker>();
        var timing = server.ResolveDependency<IGameTiming>();
        var decoy = prototypes.Index(new ProtoId<GamePresetPrototype>(HiddenPresetFixture));
        var target = prototypes.Index(decoy.SecretTarget!.Value);
        var nextPreset = prototypes.Index(new ProtoId<GamePresetPrototype>("Sandbox"));

        await server.WaitAssertion(() =>
        {
            var hidden = prototypes.EnumeratePrototypes<GamePresetPrototype>()
                .Where(preset => preset.SecretTarget != null)
                .ToArray();
            foreach (var preset in hidden)
            {
                Assert.That(preset.ShowInVote, Is.False);
                var actual = prototypes.Index(preset.SecretTarget!.Value);
                ticker.SetGamePreset(preset, resetDelay: 1);
                Assert.That(ticker.Preset, Is.SameAs(actual));
                Assert.That(ticker.PublicPreset, Is.SameAs(preset));
            }

            ticker.SetGamePreset(nextPreset);
            Assert.That(ticker.PublicPreset, Is.SameAs(ticker.Preset));

            ticker.RestartRound();
            ticker.SetGamePreset(decoy, resetDelay: 1);
            Assert.That(ticker.DelayStart(timing.CurTime + TimeSpan.FromSeconds(15) - ticker.LobbyRoundStartTime!.Value), Is.True);
        });

        await server.WaitRunTicks(1);
        await server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
            Assert.That(ticker.CurrentPreset, Is.SameAs(target));
            Assert.That(ticker.PublicPreset, Is.SameAs(decoy));

            ticker.StartRound(force: true);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.CurrentPreset, Is.SameAs(target));
            Assert.That(ticker.PublicPreset, Is.SameAs(decoy));
            ticker.SetGamePreset(nextPreset, resetDelay: 1);
            Assert.That(ticker.PublicPreset, Is.SameAs(decoy),
                "Selecting the next preset must not reveal the active one.");
            ticker.RestartRound();
        });

        await pair.CleanReturnAsync();
    }

}
