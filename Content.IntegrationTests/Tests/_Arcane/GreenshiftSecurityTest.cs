// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Communications;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.AlertLevel;
using Content.Shared.Communications;
using Content.Shared.Station.Components;
using Content.Shared.Storage.Components;
using Content.Trauma.Shared.Areas;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class GreenshiftSecurityTest : GameTest
{
    private static readonly EntProtoId Rule = "ArcaneGreenshiftSecurity";

    [Test]
    public async Task ReplacesOnlySecurityStockAndLimitsOnlyConsoleAlerts()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var inside = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
            var outside = inside.Offset(new Vector2(1, 0));
            Server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, outside, map.Tile.Tile);
            var station = SEntMan.SpawnAttachedTo(null, inside);
            SEntMan.AddComponent<StationDataComponent>(station);
            SEntMan.AddComponent<AlertLevelComponent>(station);
            Server.System<ServerStationSystem>().AddGridToStation(station, map.Grid);
            var console = SEntMan.SpawnAttachedTo(null, inside);
            SEntMan.AddComponent<CommunicationsConsoleComponent>(console);
            var actor = SEntMan.SpawnAttachedTo(null, inside);
            var alerts = Server.System<AlertLevelSystem>();

            SEntMan.SpawnAttachedTo("AreaArmory", inside);
            SEntMan.SpawnAttachedTo("AreaHallway", outside);
            var armorySafe = SEntMan.SpawnAttachedTo("GunSafeHunter", inside);
            var areas = Server.System<AreaSystem>();
            Assert.That(areas.GetArea(armorySafe), Is.Not.Null, "The mapped safe must be in the armory area.");
            Assert.That(areas.GetAreaDepartment(areas.GetArea(armorySafe)!.Value)?.Id, Is.EqualTo("Security"));
            var hallwaySafe = SEntMan.SpawnAttachedTo("GunSafeHunter", outside);
            var locker = SEntMan.SpawnAttachedTo("LockerSecurity", inside);
            Assert.That(SEntMan.TrySpawnInContainer("WeaponLaserSidearm", locker, "entity_storage", out var sidearm), Is.True);
            Assert.That(SEntMan.TrySpawnInContainer("Crowbar", locker, "entity_storage", out var crowbar), Is.True);
            var liveAmmo = SEntMan.SpawnAttachedTo("MagazinePistol", inside);
            var practiceAmmo = SEntMan.SpawnAttachedTo("MagazinePistolPractice", inside);

            var initialized = new RoundstartMapInitializedEvent(map.MapId);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref initialized);
            Assert.That(SEntMan.EntityExists(armorySafe), Is.True);
            Assert.That(alerts.IsConsoleAlertLevelAllowed(station, "Violet"), Is.True);

            var ticker = Server.System<ServerGameTicker>();
            Assert.That(ticker.StartGameRule(Rule, out var rule), Is.True);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref initialized);

            Assert.That(alerts.IsConsoleAlertLevelAllowed(station, "Violet"), Is.False);
            Assert.That(SEntMan.EntityExists(armorySafe), Is.False);
            Assert.That(SEntMan.EntityExists(hallwaySafe), Is.True);
            Assert.That(SEntMan.EntityExists(liveAmmo), Is.False);
            Assert.That(SEntMan.EntityExists(practiceAmmo), Is.True);
            Assert.That(SEntMan.EntityExists(sidearm!.Value), Is.False);

            var replacement = EntityUid.Invalid;
            var safes = SEntMan.EntityQueryEnumerator<EntityStorageComponent, MetaDataComponent>();
            while (safes.MoveNext(out var uid, out var storage, out var meta))
            {
                if (meta.EntityPrototype?.ID != "GunSafeEmptyRed")
                    continue;

                Assert.That(replacement, Is.EqualTo(EntityUid.Invalid), "Only the armory safe should be replaced.");
                Assert.That(storage.Contents.ContainedEntities, Is.Empty);
                replacement = uid;
            }

            Assert.That(replacement, Is.Not.EqualTo(EntityUid.Invalid));
            var reader = SEntMan.GetComponent<AccessReaderComponent>(replacement);
            var access = Server.System<AccessReaderSystem>();
            Assert.That(access.IsAllowed([new ProtoId<AccessLevelPrototype>("SyndicateAgent")], [], replacement, reader), Is.True);
            Assert.That(access.IsAllowed([new ProtoId<AccessLevelPrototype>("Armory")], [], replacement, reader), Is.False);
            var stock = SEntMan.GetComponent<EntityStorageComponent>(locker).Contents.ContainedEntities;
            Assert.That(stock, Does.Contain(crowbar!.Value));
            Assert.That(stock.Any(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "WeaponDisablerPractice"), Is.True);

            Assert.That(alerts.IsConsoleAlertLevelAllowed(station, "Blue"), Is.True);
            Assert.That(alerts.IsConsoleAlertLevelAllowed(station, "Yellow"), Is.True);
            Assert.That(alerts.IsConsoleAlertLevelAllowed(station, "Red"), Is.False);
            SEntMan.EventBus.RaiseLocalEvent(console, new CommunicationsConsoleSelectAlertLevelMessage("Violet") { Actor = actor });
            Assert.That(alerts.TryGetLevel(station, out var level) && level.Value.Id == "Green", Is.True);
            SEntMan.EventBus.RaiseLocalEvent(console, new CommunicationsConsoleSelectAlertLevelMessage("Yellow") { Actor = actor });
            Assert.That(alerts.TryGetLevel(station, out level) && level.Value.Id == "Yellow", Is.True);
            alerts.SetLevel(station, "Violet", playSound: false, announce: false, force: true);
            Assert.That(alerts.TryGetLevel(station, out level) && level.Value.Id == "Violet", Is.True);

            ticker.EndGameRule(rule!.Value);
        });
    }
}
