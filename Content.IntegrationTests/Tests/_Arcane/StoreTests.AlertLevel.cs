// Arcane-Start
using System.Linq;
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
    [Test]
    public async Task BioweaponPurchaseRechecksTheCurrentStationAlert()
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
            Assert.That(listing.Cost["Spesos"], Is.EqualTo(FixedPoint2.New(25000)));
            store.Balance["Spesos"] = 50000;
            listing.RestockTime = TimeSpan.Zero;

            foreach (var level in new[] { "Green", "Blue", "Yellow", "Violet", "Red", "Gamma", "Epsilon", "DeltaNuke", "DeltaBlob", "DeltaDelam", "DeltaSling", "Omicron", "Octarine" })
            {
                alerts.SetLevel(station, level, playSound: false, announce: false, force: true);
                var available = stores.GetAvailableListings(human, caller, store).Any(item => item.ID == "Bioweapon");
                Assert.That(available, Is.EqualTo(level is not ("Green" or "Blue" or "Yellow" or "Violet")), level);
            }

            alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
            stores.UpdateUserInterface(human, caller, store);
            Assert.That(store.LastAvailableListings.Any(item => item.ID == "Bioweapon"), Is.True);
            alerts.SetLevel(station, "Blue", playSound: false, announce: false, force: true);
            SEntMan.EventBus.RaiseLocalEvent(caller, new StoreBuyListingMessage(listing.ID, null) { Actor = human });
            Assert.That(store.Balance["Spesos"], Is.EqualTo(FixedPoint2.New(50000)),
                "A stale red-alert listing must not authorize a purchase after downgrade.");
            alerts.SetLevel(station, "Red", playSound: false, announce: false, force: true);
            SEntMan.EventBus.RaiseLocalEvent(caller, new StoreBuyListingMessage(listing.ID, null) { Actor = human });
            Assert.That(store.Balance["Spesos"], Is.EqualTo(FixedPoint2.New(25000)));
            SEntMan.DeleteEntity(station);
        });
    }
}
// Arcane-End
