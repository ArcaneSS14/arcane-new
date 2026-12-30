using System.Linq;
using Content.Arcane.Server.Store;
using Content.Server.Station.Systems;
using Content.Server.Store.Systems;
using Content.Shared.AlertLevel;
using Content.Shared.FixedPoint;
using Content.Shared.Station.Components;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests;

public sealed partial class StoreTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task PurchaseRechecksTheCurrentStationAlert(bool remoteAccess)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var station = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<StationDataComponent>(station);
            SEntMan.AddComponent<AlertLevelComponent>(station);
            SEntMan.System<ServerStationSystem>().AddGridToStation(station, map.Grid);
            var human = SEntMan.SpawnEntity("MobHuman", map.GridCoords);
            var caller = SEntMan.SpawnEntity("ReinforcementCallerHos", map.GridCoords);
            var store = SEntMan.GetComponent<StoreComponent>(caller);
            var stores = SEntMan.System<StoreSystem>();
            var alerts = SEntMan.System<AlertLevelSystem>();
            var listing = store.FullListingsCatalog.Single(item => item.ID == "Bioweapon");
            // Set an explicit allow/deny fixture instead of locking the production alert policy.
            listing.Conditions = [new StoreAlertLevelCondition { Levels = ["Red"] }];
            var price = listing.Cost["Spesos"];
            Assert.That(price, Is.GreaterThan(FixedPoint2.Zero));
            var initialBalance = price * 2;
            store.Balance["Spesos"] = initialBalance;
            listing.RestockTime = TimeSpan.Zero;

            alerts.SetLevel(station, "Blue", playSound: false, announce: false, force: true);
            stores.UpdateUserInterface(human, caller, store);
            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            var view = caller;
            if (remoteAccess)
            {
                view = SEntMan.SpawnEntity("ReinforcementCallerHos", map.GridCoords);
                SEntMan.RemoveComponent<StoreComponent>(view);
                SEntMan.AddComponent<RemoteStoreComponent>(view).Store = caller;
            }
            Assert.That(ui.TryOpenUi(view, StoreUiKey.Key, human), Is.True);
            Assert.That(store.LastAvailableListings.Any(item => item.ID == "Bioweapon"), Is.False);
            Assert.That(ui.TryGetUiState<StoreUpdateState>(caller, StoreUiKey.Key, out var previousState), Is.True);
            SEntMan.EventBus.RaiseLocalEvent(view, new StoreRequestUpdateInterfaceMessage { Actor = human, Entity = SEntMan.GetNetEntity(view) });
            Assert.That(ui.TryGetUiState<StoreUpdateState>(caller, StoreUiKey.Key, out var refreshedState), Is.True);
            Assert.That(refreshedState, Is.Not.SameAs(previousState));
            Assert.That(ui.TryGetUiState<StoreUpdateState>(view, StoreUiKey.Key, out var viewState), Is.True);
            Assert.That(viewState, Is.SameAs(refreshedState));
            var otherStation = SEntMan.SpawnEntity(null, map.GridCoords);
            SEntMan.AddComponent<AlertLevelComponent>(otherStation);
            var unchanged = store.LastAvailableListings;
            alerts.SetLevel(otherStation, "Red", playSound: false, announce: false, force: true);
            Assert.That(store.LastAvailableListings, Is.SameAs(unchanged), "Another station's alert must not refresh this store.");
            SEntMan.DeleteEntity(otherStation);
            alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
            Assert.That(store.LastAvailableListings.Any(item => item.ID == "Bioweapon"), Is.True);
            Assert.That(ui.TryGetUiState<StoreUpdateState>(view, StoreUiKey.Key, out var redState), Is.True);
            Assert.That(redState!.Listings.Any(item => item.ID == "Bioweapon"), Is.True);
            alerts.SetLevel(station, "Blue", playSound: false, announce: false, force: true);
            Assert.That(store.LastAvailableListings.Any(item => item.ID == "Bioweapon"), Is.False);
            Assert.That(ui.TryGetUiState<StoreUpdateState>(view, StoreUiKey.Key, out var blueState), Is.True);
            Assert.That(blueState!.Listings.Any(item => item.ID == "Bioweapon"), Is.False);

            // Even a forged request using a previously visible listing must be rejected.
            SEntMan.EventBus.RaiseLocalEvent(view, new StoreBuyListingMessage(listing.ID, null) { Actor = human });
            Assert.That(store.Balance["Spesos"], Is.EqualTo(initialBalance),
                "A stale red-alert listing must not authorize a purchase after downgrade.");
            alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
            SEntMan.EventBus.RaiseLocalEvent(view, new StoreBuyListingMessage(listing.ID, null) { Actor = human });
            Assert.That(store.Balance["Spesos"], Is.EqualTo(initialBalance - price));
            ui.CloseUi(view, StoreUiKey.Key);
            SEntMan.DeleteEntity(station);
        });
    }
}
