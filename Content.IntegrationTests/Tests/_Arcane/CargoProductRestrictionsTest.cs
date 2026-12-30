using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.AlertLevel;
using Content.Shared.Cargo;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class CargoProductRestrictionsTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: accessLevel
          id: TestCargoProductAccess

        - type: accessLevel
          id: TestCargoSecondProductAccess

        - type: cargoProduct
          id: TestCargoUnrestrictedProduct
          category: cargoproduct-category-name-armory
          icon: { sprite: Objects/Tools/screwdriver.rsi, state: screwdriver-map }
          product: Screwdriver
          cost: 100

        - type: cargoProduct
          parent: TestCargoUnrestrictedProduct
          id: TestCargoAccessOnlyProduct
          requiredAccess: [TestCargoProductAccess, TestCargoSecondProductAccess]

        - type: cargoProduct
          parent: TestCargoAccessOnlyProduct
          id: TestCargoAlternativeProduct
          requiredAlerts: [Red]

        - type: cargoProduct
          parent: TestCargoUnrestrictedProduct
          id: TestCargoEmptyAccessProduct
          requiredAccess: []

        - type: entity
          id: TestCargoProductRestrictionDestination
          components:
          - type: CargoTelepad
            currentState: Idle
        """;

    [Test]
    public async Task OrderApprovalRespectsProductAlternativesAndAccountAccess()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var station = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<StationDataComponent>(station);
            SEntMan.AddComponent<AlertLevelComponent>(station);
            var bank = SEntMan.AddComponent<StationBankAccountComponent>(station);
            var database = SEntMan.AddComponent<StationCargoOrderDatabaseComponent>(station);
            SEntMan.System<ServerStationSystem>().AddGridToStation(station, map.Grid);

            var actor = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            SEntMan.EnsureComponent<AccessComponent>(actor);
            var access = SEntMan.System<SharedAccessSystem>();
            var alerts = SEntMan.System<AlertLevelSystem>();
            var cargo = SEntMan.System<CargoSystem>();
            var destination = SEntMan.SpawnEntity("TestCargoProductRestrictionDestination", map.GridCoords);
            var console = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<CargoOrderConsoleComponent>(console).Destination = SEntMan.GetNetEntity(destination);

            ProtoId<CargoAccountPrototype> accountId = "Cargo";
            var approvalAccess = SProtoMan.Index(accountId).ApproveAccess;
            ProtoId<CargoProductPrototype> alternativeProduct = "TestCargoAlternativeProduct";
            ProtoId<CargoProductPrototype> accessOnlyProduct = "TestCargoAccessOnlyProduct";
            ProtoId<AccessLevelPrototype> productAccess = "TestCargoSecondProductAccess";

            database.Orders[accountId] = [];
            Assert.That(cargo.TrySetBankAccount((station, bank), accountId, SProtoMan.Index(alternativeProduct).Cost * 5),
                Is.True);

            CargoOrderData Queue(ProtoId<CargoProductPrototype> productId)
            {
                var order = new CargoOrderData(CargoSystem.GenerateOrderId(database), productId, 1, "Test", "Test", accountId);
                Assert.That(cargo.TryAddOrder(station, accountId, order, database), Is.True);
                return order;
            }

            void AssertApproval(CargoOrderData order, bool allowed, string reason,
                ProtoId<AccessLevelPrototype>[] tags, EmagType emag = EmagType.None)
            {
                Assert.That(access.TrySetTags(actor, tags), Is.True);
                if (emag != EmagType.None)
                    SEntMan.EnsureComponent<EmaggedComponent>(console).EmagType = emag;
                else if (SEntMan.HasComponent<EmaggedComponent>(console))
                    SEntMan.RemoveComponent<EmaggedComponent>(console);

                var balance = cargo.GetBalanceFromAccount((station, bank), accountId);
                var cost = SProtoMan.Index(order.Product).Cost;
                Assert.That(balance, Is.GreaterThanOrEqualTo(cost), "Funds must not mask a restriction failure.");

                SEntMan.EventBus.RaiseLocalEvent(console,
                    new CargoConsoleApproveOrderMessage(order.OrderId)
                    {
                        Actor = actor,
                        Entity = SEntMan.GetNetEntity(console),
                    });

                Assert.That(order.Approved, Is.EqualTo(allowed), reason);
                Assert.That(database.Orders[accountId].Contains(order), Is.EqualTo(!allowed), reason);
                Assert.That(cargo.GetBalanceFromAccount((station, bank), accountId),
                    Is.EqualTo(balance - (allowed ? cost : 0)), reason);
            }

            alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
            var orderBeforeDowngrade = Queue(alternativeProduct);
            alerts.SetLevel(station, "Green", playSound: false, announce: false, force: true);

            AssertApproval(orderBeforeDowngrade, false, "Approval must use the current alert, not the queued alert.",
                [approvalAccess]);
            AssertApproval(orderBeforeDowngrade, false, "A product credential must not grant account approval.",
                [productAccess]);
            AssertApproval(orderBeforeDowngrade, true, "One valid product credential substitutes for the alert.",
                [approvalAccess, productAccess]);

            alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
            AssertApproval(Queue(alternativeProduct), true, "An allowed alert does not require the product credential.",
                [approvalAccess]);
            alerts.SetLevel(station, "Green", playSound: false, announce: false, force: true);

            AssertApproval(Queue(alternativeProduct), false, "An interaction emag does not grant account approval.",
                [], EmagType.Interaction);
            AssertApproval(Queue(alternativeProduct), true, "An interaction emag bypasses the alert alternative.",
                [approvalAccess], EmagType.Interaction);
            AssertApproval(Queue(accessOnlyProduct), false, "An interaction emag cannot bypass an access-only product.",
                [approvalAccess], EmagType.Interaction);
            AssertApproval(Queue(alternativeProduct), false, "An access emag does not bypass product restrictions.",
                [], EmagType.Access);
            AssertApproval(Queue(accessOnlyProduct), true, "An access emag bypasses only account approval.",
                [productAccess], EmagType.Access);
            AssertApproval(Queue("TestCargoEmptyAccessProduct"), false, "An empty access list must not allow the purchase.",
                [approvalAccess, productAccess]);

            SEntMan.DeleteEntity(station);
        });
    }
}
