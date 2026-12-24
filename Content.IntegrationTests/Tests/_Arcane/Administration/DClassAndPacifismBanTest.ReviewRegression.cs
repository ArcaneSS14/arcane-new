#nullable enable
using System.Linq;
using Content.Server.Mind;
using Content.Shared._Arcane.Administration;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Binary.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.EntitySystems;
using Content.Trauma.Server.CosmicCult;
using Content.Trauma.Server.CosmicCult.Components;
using Content.Trauma.Shared.CosmicCult;
using Content.Trauma.Shared.CosmicCult.Components;
using GasCanisterComponent = Content.Shared.Atmos.Piping.Unary.Components.GasCanisterComponent;

namespace Content.IntegrationTests.Tests._Arcane.Administration;

public sealed partial class DClassAndPacifismBanTest
{
    [Test]
    public async Task HeldFoodAllowsWorldInteractionsAndForbiddenContainersRemainBlocked()
    {
        await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            var blockers = SEntMan.System<ActionBlockerSystem>();
            var ingestion = SEntMan.System<IngestionSystem>();
            var targets = new[] { SpawnOnMap("Paper"), SpawnOnMap("Table"), SpawnOnMap("Airlock") };
            var other = SpawnOnMap("MobHuman");
            foreach (var (id, restricted) in new[]
                     {
                         ("FoodBurgerPlain", false),
                         ("DrinkColaBottleFull", false),
                         ("DrinkWaterBottleFull", true),
                     })
            {
                var held = SpawnOnMap(id);
                // Water bottles inherit the prohibited FitsInDispenser category. Forced hand insertion must not bypass it.
                Assert.That(Hands.TryPickup(_body, held, checkActionBlocker: false), Is.True);
                foreach (var target in targets)
                    Assert.That(blockers.CanInteract(_body, target), Is.EqualTo(!restricted), id);
                Assert.That(blockers.CanInteract(_body, other), Is.False);
                Assert.That(ingestion.TryIngest(_body, other, held), Is.False);
                var pulling = SEntMan.System<PullingSystem>();
                Assert.That(pulling.TryStartPull(_body, other), Is.True);
                Assert.That(pulling.TryStopPull(other, SComp<PullableComponent>(other), _body, ignoreGrab: true), Is.True);
                Assert.That(Hands.TryDrop(_body, held), Is.True);
            }
        });
    }

    [Test]
    public async Task SolutionTransferOnlyHandlesRealContainers()
    {
        await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            var bottle = SpawnOnMap("DrinkWaterBottleFull");
            SEntMan.System<OpenableSystem>().SetOpen(bottle);
            Assert.That(Hands.TryPickup(_body, bottle, checkActionBlocker: false), Is.True);
            var restriction = SComp<PunishmentRestrictionComponent>(_body);
            foreach (var target in new EntityUid?[] { null, SpawnOnMap("Paper"), SpawnOnMap("Table") })
            {
                restriction.NextPopupTime = TimeSpan.Zero;
                var interaction = new AfterInteractEvent(_body, bottle, target, TestMap!.GridCoords, true);
                SEntMan.EventBus.RaiseLocalEvent(bottle, interaction);
                Assert.That(interaction.Handled, Is.False, "Non-container clicks must remain unhandled.");
                Assert.That(restriction.NextPopupTime, Is.EqualTo(TimeSpan.Zero), "A world click must not show a blocked-action popup.");
            }

            var beaker = SpawnOnMap("Beaker");
            var solutions = SEntMan.System<SharedSolutionContainerSystem>();
            Assert.That(solutions.TryGetSolution(beaker, "beaker", out var targetSolution), Is.True);
            var transfer = new AfterInteractEvent(_body, bottle, beaker, TestMap!.GridCoords, true);
            SEntMan.EventBus.RaiseLocalEvent(bottle, transfer);
            Assert.That(transfer.Handled, Is.True);
            Assert.That(targetSolution!.Value.Comp.Solution.Volume, Is.EqualTo(FixedPoint2.Zero));
        });
    }

    [Test]
    public async Task CosmicConversionRejectsPunishmentBeforeConsumingAction()
    {
        EntityUid converter = default;
        await Server.WaitAssertion(() => converter = CreateCosmicConverter());
        var ban = await CreateBan(BanType.HardPacifism);
        await Server.WaitAssertion(() =>
        {
            var actions = SEntMan.System<SharedActionsSystem>();
            EntProtoId conversionId = "ActionCosmicConversion";
            var action = actions.AddAction(converter, conversionId);
            Assert.That(action, Is.Not.Null);
            var before = STryComp<DoAfterComponent>(converter, out var previous) ? previous.DoAfters.Count : 0;
            var attempt = new CosmicConversionEvent
            {
                Performer = converter,
                Target = _body,
                Action = SEntity<ActionComponent>(action!.Value),
            };
            SEntMan.EventBus.RaiseLocalEvent(converter, attempt);
            Assert.That(attempt.Handled, Is.False);
            Assert.That(actions.GetActions(converter).Any(owned => owned.Owner == action), Is.True);
            Assert.That(STryComp<DoAfterComponent>(converter, out var current) ? current.DoAfters.Count : 0, Is.EqualTo(before));
            var cult = SEntMan.System<CosmicCultRuleSystem>();
            Assert.That(cult.AssociatedGamerule(converter), Is.Not.Null);
            Assert.That(SHasComp<CosmicLesserCultistComponent>(_body), Is.False);
            cult.CosmicConversion(converter, _body);
            Assert.That(SHasComp<CosmicLesserCultistComponent>(_body), Is.False);
        });
        await Pardon(ban);
        await Server.WaitAssertion(() =>
        {
            SEntMan.System<CosmicCultRuleSystem>().CosmicConversion(converter, _body);
            Assert.That(SHasComp<CosmicLesserCultistComponent>(_body), Is.True,
                "The same converter must convert the same body once the punishment is lifted.");
        });
    }

    [Test]
    public async Task SafeCanisterCannotEjectDangerousTank()
    {
        await CreateBan(BanType.HardPacifism);
        foreach (var oxygen in new[] { false, true })
        foreach (var gas in new[] { Gas.Plasma, Gas.Tritium })
        {
            EntityUid canister = default;
            EntityUid tank = default;
            GasCanisterComponent canisterComp = default!;
            double ejectSeconds = 0;
            await Server.WaitAssertion(() =>
            {
                canister = SSpawnAtPosition("StorageCanister", SComp<TransformComponent>(_body).Coordinates.Offset(Vector2.UnitX));
                canisterComp = SComp<GasCanisterComponent>(canister);
                canisterComp.Air.Clear();
                if (oxygen)
                    canisterComp.Air.SetMoles(Gas.Oxygen, 100);
                tank = SpawnOnMap("OxygenTankFilled");
                var tankComp = SComp<GasTankComponent>(tank);
                tankComp.Air.Clear();
                tankComp.Air.SetMoles(gas, 10);
                Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(canister, canisterComp.ContainerName, tank, null), Is.True);
                ejectSeconds = canisterComp.GasTankSlot.EjectDelay?.TotalSeconds ?? 0;
            });
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.System<SharedUserInterfaceSystem>().TryOpenUi(canister, GasCanisterUiKey.Key, _body), Is.True);
                SEntMan.EventBus.RaiseLocalEvent(canister, new GasCanisterHoldingTankEjectMessage { Actor = _body });
            });
            await Pair.RunSeconds((float)ejectSeconds + 1f);
            await Server.WaitAssertion(() =>
            {
                Assert.That(canisterComp.GasTankSlot.Item, Is.EqualTo(tank), $"{gas}, oxygen canister: {oxygen}");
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

    private EntityUid CreateCosmicConverter()
    {
        var converter = SpawnOnMap("MobHuman");
        var minds = SEntMan.System<MindSystem>();
        var mind = minds.CreateMind(null, "Cosmic conversion control");
        minds.TransferTo(mind, converter);
        var rule = SpawnOnMap("CosmicCult");
        SEntMan.System<CosmicCultRuleSystem>().TryStartCult(converter, SEntity<CosmicCultRuleComponent>(rule));
        Assert.That(SHasComp<CosmicCultComponent>(converter), Is.True);
        return converter;
    }
}
