using System.Collections.Generic;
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

        - type: accessLevel
          id: TestCargoUnrelatedAccess

        - type: cargoProduct
          id: TestCargoAlternativeProduct
          category: cargoproduct-category-name-armory
          icon: { sprite: Objects/Tools/screwdriver.rsi, state: screwdriver-map }
          product: Screwdriver
          cost: 100
          requiredAlerts: [Red]
          requiredAccess: [TestCargoProductAccess, TestCargoSecondProductAccess]

        - type: cargoProduct
          id: TestCargoAlertOnlyProduct
          category: cargoproduct-category-name-armory
          icon: { sprite: Objects/Tools/screwdriver.rsi, state: screwdriver-map }
          product: Screwdriver
          cost: 100
          requiredAlerts: [Red]

        - type: cargoProduct
          id: TestCargoAlertEmptyAccessProduct
          category: cargoproduct-category-name-armory
          icon: { sprite: Objects/Tools/screwdriver.rsi, state: screwdriver-map }
          product: Screwdriver
          cost: 100
          requiredAlerts: [Red]
          requiredAccess: []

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
          parent: TestCargoUnrestrictedProduct
          id: TestCargoEmptyAccessProduct
          requiredAccess: []

        - type: cargoProduct
          parent: TestCargoUnrestrictedProduct
          id: TestCargoEmptyAlertProduct
          requiredAlerts: []

        - type: cargoProduct
          parent: TestCargoUnrestrictedProduct
          id: TestCargoEmptyAlertWithAccessProduct
          requiredAlerts: []
          requiredAccess: [TestCargoProductAccess]

        - type: cargoProduct
          parent: TestCargoUnrestrictedProduct
          id: TestCargoEmptyAlternativesProduct
          requiredAlerts: []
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
            var access = SEntMan.EnsureComponent<AccessComponent>(actor);
            var accessSystem = SEntMan.System<SharedAccessSystem>();
            var alerts = SEntMan.System<AlertLevelSystem>();
            var cargo = SEntMan.System<CargoSystem>();
            var destination = SEntMan.SpawnEntity("TestCargoProductRestrictionDestination", map.GridCoords);
            var console = SEntMan.SpawnEntity(null, map.GridCoords);
            var component = SEntMan.AddComponent<CargoOrderConsoleComponent>(console);
            component.Destination = SEntMan.GetNetEntity(destination);

            ProtoId<CargoAccountPrototype> accountId = "Cargo";
            var approvalAccess = SProtoMan.Index(accountId).ApproveAccess;
            database.Orders[accountId] = [];

            ProtoId<AccessLevelPrototype> productAccess = "TestCargoProductAccess";
            ProtoId<AccessLevelPrototype> secondProductAccess = "TestCargoSecondProductAccess";
            ProtoId<AccessLevelPrototype> unrelatedAccess = "TestCargoUnrelatedAccess";

            void TryApproval(
                ProtoId<CargoProductPrototype> productId,
                ProtoId<AlertLevelPrototype> level,
                bool hasAccountAccess,
                ProtoId<AccessLevelPrototype>? extraAccess,
                EmagType emag,
                bool expected,
                ProtoId<AlertLevelPrototype>? queuedAt = null)
            {
                alerts.SetLevel(station, queuedAt ?? level, playSound: false, announce: false, force: true);

                var tags = new List<ProtoId<AccessLevelPrototype>>();
                if (hasAccountAccess)
                    tags.Add(approvalAccess);
                if (extraAccess is { } tag)
                    tags.Add(tag);
                Assert.That(accessSystem.TrySetTags(actor, tags, access), Is.True);

                if (emag == EmagType.None)
                {
                    if (SEntMan.HasComponent<EmaggedComponent>(console))
                        SEntMan.RemoveComponent<EmaggedComponent>(console);
                }
                else
                    SEntMan.EnsureComponent<EmaggedComponent>(console).EmagType = emag;

                var product = SProtoMan.Index(productId);
                var order = new CargoOrderData(
                    CargoSystem.GenerateOrderId(database), productId, 1, "Test", "Test", accountId);
                Assert.That(cargo.TryAddOrder(station, accountId, order, database), Is.True);
                if (queuedAt is { } queuedLevel)
                {
                    Assert.That(order.Approved, Is.False);
                    Assert.That(alerts.TryGetLevel(station, out var currentLevel), Is.True);
                    Assert.That(currentLevel, Is.EqualTo(queuedLevel));
                    alerts.SetLevel(station, level, playSound: false, announce: false, force: true);
                    Assert.That(alerts.TryGetLevel(station, out currentLevel), Is.True);
                    Assert.That(currentLevel, Is.EqualTo(level));
                }

                var balance = cargo.GetBalanceFromAccount((station, bank), accountId);

                // Exercise the approval path, including account checks and fulfillment.
                SEntMan.EventBus.RaiseLocalEvent(console,
                    new CargoConsoleApproveOrderMessage(order.OrderId)
                    {
                        Actor = actor,
                        Entity = SEntMan.GetNetEntity(console),
                    });

                var context = $"{productId}, queued {queuedAt ?? level}, approved at {level}, account {hasAccountAccess}, extra {extraAccess}, emag {emag}";
                Assert.That(order.Approved, Is.EqualTo(expected), context);
                Assert.That(database.Orders[accountId].Contains(order), Is.EqualTo(!expected), context);
                Assert.That(cargo.GetBalanceFromAccount((station, bank), accountId),
                    Is.EqualTo(balance - (expected ? product.Cost : 0)), context);

                if (!expected)
                    database.Orders[accountId].Remove(order);
            }

            // Either listed alert or access is sufficient; recheck the current state at approval.
            TryApproval("TestCargoAlternativeProduct", "Red", true, null, EmagType.None, true);
            TryApproval("TestCargoAlternativeProduct", "Green", true, null, EmagType.None, false,
                queuedAt: new ProtoId<AlertLevelPrototype>("Red"));
            TryApproval("TestCargoAlternativeProduct", "Green", true, unrelatedAccess, EmagType.None, false);
            TryApproval("TestCargoAlternativeProduct", "Green", true, productAccess, EmagType.None, true,
                queuedAt: new ProtoId<AlertLevelPrototype>("Red"));
            TryApproval("TestCargoAlternativeProduct", "Green", true, secondProductAccess, EmagType.None, true);

            // The product credential must never grant the account's approval permission.
            TryApproval("TestCargoAlternativeProduct", "Green", false, productAccess, EmagType.None, false);

            // Omitted and empty access alternatives preserve the existing alert-only behaviour.
            TryApproval("TestCargoAlertOnlyProduct", "Green", true, productAccess, EmagType.None, false);
            TryApproval("TestCargoAlertOnlyProduct", "Red", true, null, EmagType.None, true);
            TryApproval("TestCargoAlertEmptyAccessProduct", "Green", true, productAccess, EmagType.None, false);
            TryApproval("TestCargoUnrestrictedProduct", "Green", true, null, EmagType.None, true);

            // Native emag flags remain separate and retain their previous permissions.
            TryApproval("TestCargoAlertOnlyProduct", "Green", true, null, EmagType.Interaction, true);
            TryApproval("TestCargoAlertOnlyProduct", "Green", false, null, EmagType.Interaction, false);
            TryApproval("TestCargoAlternativeProduct", "Green", false, null, EmagType.Access, false);
            TryApproval("TestCargoAlternativeProduct", "Green", false, productAccess, EmagType.Access, true);

            // Access-only products cannot be unlocked by an alert or an interaction emag.
            TryApproval("TestCargoAccessOnlyProduct", "Green", true, null, EmagType.None, false);
            TryApproval("TestCargoAccessOnlyProduct", "Red", true, unrelatedAccess, EmagType.None, false);
            TryApproval("TestCargoAccessOnlyProduct", "Green", true, productAccess, EmagType.None, true);
            TryApproval("TestCargoAccessOnlyProduct", "Red", true, secondProductAccess, EmagType.None, true);
            TryApproval("TestCargoAccessOnlyProduct", "Green", false, productAccess, EmagType.None, false);
            TryApproval("TestCargoAccessOnlyProduct", "Green", true, null, EmagType.Interaction, false);
            TryApproval("TestCargoAccessOnlyProduct", "Green", false, null, EmagType.Access, false);
            TryApproval("TestCargoAccessOnlyProduct", "Green", false, productAccess, EmagType.Access, true);

            // An empty configured list matches nothing; a null list means no alternative.
            TryApproval("TestCargoEmptyAccessProduct", "Red", true, productAccess, EmagType.None, false);
            TryApproval("TestCargoEmptyAccessProduct", "Red", true, productAccess, EmagType.Interaction, false);
            TryApproval("TestCargoEmptyAlertProduct", "Red", true, productAccess, EmagType.None, false);
            TryApproval("TestCargoEmptyAlertProduct", "Green", true, null, EmagType.Interaction, true);
            TryApproval("TestCargoEmptyAlertWithAccessProduct", "Red", true, null, EmagType.None, false);
            TryApproval("TestCargoEmptyAlertWithAccessProduct", "Green", true, productAccess, EmagType.None, true);
            TryApproval("TestCargoEmptyAlternativesProduct", "Red", true, productAccess, EmagType.None, false);

            // The actual armory product accepts Blue or Captain access on Green,
            // but its access alternative does not replace account approval access.
            ProtoId<CargoProductPrototype> armoryMelee = "ArmoryMelee";
            ProtoId<AccessLevelPrototype> captain = "Captain";
            Assert.That(cargo.TrySetBankAccount((station, bank), accountId, SProtoMan.Index(armoryMelee).Cost * 2), Is.True);
            TryApproval(armoryMelee, "Green", true, null, EmagType.None, false);
            TryApproval(armoryMelee, "Green", false, captain, EmagType.None, false);
            TryApproval(armoryMelee, "Green", true, captain, EmagType.None, true);
            TryApproval(armoryMelee, "Blue", true, null, EmagType.None, true);

            SEntMan.DeleteEntity(station);
        });
    }
}
