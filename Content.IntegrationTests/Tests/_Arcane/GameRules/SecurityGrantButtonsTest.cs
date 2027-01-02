using System.Linq;
using Content.Arcane.Server.GameRules.SecretPlus;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.GameTicking;
using Content.Shared.Inventory;
using Content.Trauma.Common.CCVar;
using Content.Trauma.Client.Antag.UI;
using Content.Trauma.Shared.Antag;
using Moq;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Arcane.GameRules;

public sealed class SecurityGrantButtonsTest : InteractionTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [Test]
    public async Task StationGrantRequiresAnAvailableBudgetAndSharesSuccessAcrossButtons()
    {
        await Server.WaitAssertion(() =>
        {
            var ticker = SEntMan.System<ServerGameTicker>();
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            foreach (var existing in ticker.GetActiveGameRules<SecretPlusComponent>().ToArray())
                ticker.EndGameRule(existing.Owner);

            var system = SEntMan.System<SecretPlusSystem>();
            var cargo = SEntMan.System<SharedCargoSystem>();
            var station = SEntMan.SpawnAttachedTo("TestStation", MapData.GridCoords);
            SEntMan.System<ServerStationSystem>().AddGridToStation(station, MapData.Grid);
            SEntMan.EnsureComponent<StationBankAccountComponent>(station);

            var actor = SEntMan.SpawnAttachedTo("MobHuman", MapData.GridCoords);
            var first = SEntMan.SpawnAttachedTo("SecAntagSummoner", MapData.GridCoords);
            var second = SEntMan.SpawnAttachedTo("SecAntagSummoner", MapData.GridCoords);
            var reward = SEntMan.GetComponent<AntagSummonerComponent>(first).Reward;
            var config = Server.ResolveDependency<IConfigurationManager>();
            var minPlayers = config.GetCVar(TraumaCVars.AntagSummonerMinPlayers);
            var now = ticker.RoundStartTimeSpan + TimeSpan.FromMinutes(30);
            var clock = new Mock<IGameTiming>();
            clock.SetupGet(t => t.CurTime).Returns(() => now);
            var deps = IDependencyCollection.CreateFrom(SEntMan.EntitySysManager.DependencyCollection);
            deps.RegisterInstance<IGameTiming>(clock.Object);
            deps.BuildGraph();
            deps.InjectDependencies(system, oneOff: true);

            void Press(EntityUid button) => SEntMan.EventBus.RaiseLocalEvent(button,
                new SummonAntagMessage { Actor = actor, UiKey = AntagSummonerUiKey.Key });

            int Balance()
            {
                Assert.That(cargo.TryGetAccount(station, "Security", out var amount), Is.True);
                return amount;
            }

            try
            {
                var money = Balance();
                config.SetCVar(TraumaCVars.AntagSummonerMinPlayers, 1);
                var card = SEntMan.SpawnAttachedTo("SecurityIDCard", MapData.GridCoords);
                var inventory = SEntMan.System<InventorySystem>();
                Assert.That(inventory.TryEquip(actor, card, "id", force: true), Is.True);
                Press(first);
                Assert.That(Balance(), Is.EqualTo(money), "No native budget, no grant.");

                Assert.That(ticker.StartGameRule(new EntProtoId("SecretPlusLow"), out var rule), Is.True);
                var budget = SEntMan.GetComponent<SecretPlusComponent>(rule!.Value.Owner);
                var startingScore = budget.ChaosScore;
                Press(first);
                Assert.That(Balance(), Is.EqualTo(money), "Empty reserve must not create money or start the cooldown.");
                SecretPlusSystem.ApplyPassiveDelta(budget, -12f);

                now -= TimeSpan.FromTicks(1);
                Press(first);
                now += TimeSpan.FromTicks(1);
                config.SetCVar(TraumaCVars.AntagSummonerMinPlayers, 2);
                Press(second);
                config.SetCVar(TraumaCVars.AntagSummonerMinPlayers, 1);
                var unauthorized = SEntMan.SpawnAttachedTo("MobHuman", MapData.GridCoords);
                SEntMan.EventBus.RaiseLocalEvent(first, new SummonAntagMessage { Actor = unauthorized, UiKey = AntagSummonerUiKey.Key });
                Assert.That(system.TryReleaseSecurityGrant(station, "MissingAccount", reward), Is.False);
                Assert.That(Balance(), Is.EqualTo(money));
                Assert.That(budget.SecurityReserve, Is.EqualTo(6f));

                Press(second);
                Assert.That(Balance(), Is.EqualTo(money + reward));
                Assert.That(budget.ChaosScore, Is.EqualTo(startingScore - 12f).Within(0.0001f));
                Assert.That(budget.SecurityReserve, Is.Zero);

                SecretPlusSystem.ApplyPassiveDelta(budget, -8f);
                Press(first);
                now += TimeSpan.FromMinutes(30) - TimeSpan.FromTicks(1);
                Press(first);
                Assert.That(Balance(), Is.EqualTo(money + reward), "The cooldown belongs to the round, not to the physical item.");
                Assert.That(budget.SecurityReserve, Is.EqualTo(4f));
                now += TimeSpan.FromTicks(1);
                Press(first);
                Assert.That(Balance(), Is.EqualTo(money + reward * 2));
                Assert.That(budget.SecurityReserve, Is.Zero);
            }
            finally
            {
                config.SetCVar(TraumaCVars.AntagSummonerMinPlayers, minPlayers);
                SEntMan.EntitySysManager.DependencyCollection.InjectDependencies(system, oneOff: true);
            }
        });
        AntagSummonerWindow window = default!;
        ConfirmButton button = default!;
        var pressed = 0;
        try
        {
            await Client.WaitAssertion(() =>
            {
                window = new AntagSummonerWindow();
                button = window.FindControl<ConfirmButton>("SummonButton");
                window.OnSummonPressed += () => pressed++;
                window.OpenCentered();
                window.SetState(null);
                Assert.That(button.Disabled, Is.True);
                var now = CGameTiming.CurTime;
                window.SetState(new SecurityGrantUiState(now + TimeSpan.FromSeconds(0.25), 10000));
                Assert.That(button.Disabled, Is.True);
            });
            await Pair.RunSeconds(0.5f);
            await Client.WaitAssertion(() => Assert.That(button.Disabled, Is.False));
            await ClickControl(button);
            await Client.WaitAssertion(() =>
            {
                Assert.That(button.IsConfirming, Is.True);
                Assert.That(button.Disabled, Is.True);
                window.SetState(new SecurityGrantUiState(CGameTiming.CurTime, 10000));
                Assert.That(button.IsConfirming, Is.True, "A ready-to-ready state refresh must not cancel confirmation.");
                Assert.That(pressed, Is.Zero);
            });
            await Pair.RunSeconds(0.75f);
            await Client.WaitAssertion(() =>
            {
                Assert.That(button.IsConfirming, Is.True);
                Assert.That(button.Disabled, Is.False);
            });
            await ClickControl(button);
            await Client.WaitAssertion(() =>
            {
                Assert.That(pressed, Is.EqualTo(1));
                window.SetState(new SecurityGrantUiState(null, 10000));
                Assert.That(button.Disabled, Is.True);
            });
        }
        finally
        {
            await Client.WaitPost(() => window?.Close());
        }
    }
}
