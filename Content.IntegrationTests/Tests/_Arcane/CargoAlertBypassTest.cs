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

public sealed class CargoAlertBypassTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = """
        - type: accessLevel
          id: TestCargoAlertBypassAccess

        - type: accessLevel
          id: TestCargoSecondBypassAccess

        - type: accessLevel
          id: TestCargoUnrelatedAccess

        - type: cargoProduct
          id: TestCargoAlertBypassProduct
          category: cargoproduct-category-name-armory
          product: Screwdriver
          cost: 100
          requiredAlerts: [Red]
          alertBypassAccess: [TestCargoAlertBypassAccess, TestCargoSecondBypassAccess]

        - type: cargoProduct
          id: TestCargoAlertLegacyProduct
          category: cargoproduct-category-name-armory
          product: Screwdriver
          cost: 100
          requiredAlerts: [Red]

        - type: cargoProduct
          id: TestCargoAlertEmptyBypassProduct
          category: cargoproduct-category-name-armory
          product: Screwdriver
          cost: 100
          requiredAlerts: [Red]
          alertBypassAccess: []

        - type: cargoProduct
          id: TestCargoAlertUnrestrictedProduct
          category: cargoproduct-category-name-armory
          product: Screwdriver
          cost: 100

        - type: entity
          id: TestCargoAlertDestination
          components:
          - type: CargoTelepad
            currentState: Idle
        """;

    [Test]
    public async Task OrderApprovalRespectsAlertsBypassCredentialsAndAccountAccess()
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
            var destination = SEntMan.SpawnEntity("TestCargoAlertDestination", map.GridCoords);
            var console = SEntMan.SpawnEntity(null, map.GridCoords);
            var component = SEntMan.AddComponent<CargoOrderConsoleComponent>(console);
            component.Destination = SEntMan.GetNetEntity(destination);

            ProtoId<CargoAccountPrototype> accountId = "Cargo";
            var approvalAccess = SProtoMan.Index(accountId).ApproveAccess;
            database.Orders[accountId] = [];

            ProtoId<AccessLevelPrototype> bypassAccess = "TestCargoAlertBypassAccess";
            ProtoId<AccessLevelPrototype> secondBypassAccess = "TestCargoSecondBypassAccess";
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

                // Raise the ordinary server approval message, not CheckAlertPopup in isolation.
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

            // Alert restriction, with and without the configured credential.
            TryApproval("TestCargoAlertBypassProduct", "Red", true, null, EmagType.None, true);
            TryApproval("TestCargoAlertBypassProduct", "Green", true, null, EmagType.None, false,
                queuedAt: new ProtoId<AlertLevelPrototype>("Red"));
            TryApproval("TestCargoAlertBypassProduct", "Green", true, unrelatedAccess, EmagType.None, false);
            TryApproval("TestCargoAlertBypassProduct", "Green", true, bypassAccess, EmagType.None, true,
                queuedAt: new ProtoId<AlertLevelPrototype>("Red"));
            TryApproval("TestCargoAlertBypassProduct", "Green", true, secondBypassAccess, EmagType.None, true);

            // The alert credential must never grant the account's approval permission.
            TryApproval("TestCargoAlertBypassProduct", "Green", false, bypassAccess, EmagType.None, false);

            // Omitted and empty bypass fields preserve the previous behaviour.
            TryApproval("TestCargoAlertLegacyProduct", "Green", true, bypassAccess, EmagType.None, false);
            TryApproval("TestCargoAlertLegacyProduct", "Red", true, null, EmagType.None, true);
            TryApproval("TestCargoAlertEmptyBypassProduct", "Green", true, bypassAccess, EmagType.None, false);
            TryApproval("TestCargoAlertUnrestrictedProduct", "Green", true, null, EmagType.None, true);

            // Native emag flags remain separate and retain their previous permissions.
            TryApproval("TestCargoAlertLegacyProduct", "Green", true, null, EmagType.Interaction, true);
            TryApproval("TestCargoAlertLegacyProduct", "Green", false, null, EmagType.Interaction, false);
            TryApproval("TestCargoAlertBypassProduct", "Green", false, null, EmagType.Access, false);
            TryApproval("TestCargoAlertBypassProduct", "Green", false, bypassAccess, EmagType.Access, true);

            SEntMan.DeleteEntity(station);
        });
    }
}
