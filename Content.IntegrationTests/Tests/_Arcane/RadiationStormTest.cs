using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.StationEvents;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.StatusEffectNew;
using Content.Trauma.Server.Weather;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

[TestOf(typeof(WeatherSchedulerSystem))]
public sealed class RadiationStormTest : GameTest
{
    private static readonly EntProtoId Scheduler = "WeatherSchedulerRadiationStorm";
    private static readonly EntProtoId HazardousWeather = "WeatherRadiationStorm";

    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _effects = null!;

    [Test]
    public async Task StormRequiresGeneticistAtThirtyMinutesAndExpiresWhenClearingBegins()
    {
        await Pair.CreateTestMap();
        var map = TestMap!.MapUid;
        EntityUid scheduler = default;

        await Server.WaitPost(() =>
        {
            VerifySelection();
            Assert.That(_effects.TrySetStatusEffectDuration(map, Scheduler, out var effect), Is.True);
            scheduler = effect.Value;
        });

        await Server.WaitRunTicks(Pair.SecondsToTicks(40) + 2);

        await Server.WaitPost(() =>
        {
            Assert.That(_effects.TryGetTime(map, HazardousWeather, out var weather), Is.True);
            Assert.That(weather.EndEffectTime, Is.EqualTo(SComp<WeatherSchedulerComponent>(scheduler).NextUpdate));
        });
    }

    private void VerifySelection()
    {
        var events = SEntMan.System<EventManagerSystem>();
        (EntProtoId, double)[] pool = [("RadiationStormRule", 1)];
        var minimumTime = TimeSpan.FromMinutes(30);
        bool CanSelect(TimeSpan roundTime) => events.ListLimitedEvents(pool, roundTime, playerCount: 100).Any();

        Assert.That(CanSelect(minimumTime), Is.False, "No connected geneticist at 30:00.");
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        var body = SSpawnAtPosition("MobHuman", TestMap!.GridCoords);
        var minds = SEntMan.System<SharedMindSystem>();
        var mind = minds.CreateMind(session.UserId);
        try
        {
            minds.TransferTo(mind, body);
            SEntMan.System<SharedRoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: "Geneticist");
            Assert.That(session.AttachedEntity, Is.EqualTo(body));
            Assert.That(CanSelect(minimumTime - TimeSpan.FromSeconds(1)), Is.False, "Geneticist present at 29:59.");
            Assert.That(CanSelect(minimumTime), Is.True, "Geneticist present at 30:00.");
        }
        finally
        {
            minds.WipeMind(mind);
            Server.PlayerMan.SetAttachedEntity(session, previous);
            SEntMan.DeleteEntity(body);
        }
    }
}
