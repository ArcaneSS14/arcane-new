using System.Linq;
using Content.Goobstation.Common.CCVar;
using Content.Server.GameTicking;
using Content.Server.StationEvents.Components;
using Content.Shared.CCVar;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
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
    private static readonly EntProtoId Stormfront = "RadiationStormfrontRule";
    private static readonly EntProtoId Scheduler = "WeatherSchedulerRadiationStorm";
    private static readonly EntProtoId HazardousWeather = "WeatherRadiationStorm";

    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _effects = null!;

    [Test]
    public async Task StormRespectsConfiguredStartRequirementsAndExpiresWhenClearingBegins()
    {
        await OverrideCVar(Side.Server, CCVars.EventsEnabled, true);
        await OverrideCVar(Side.Server, GoobCVars.StationEventSpeedup, 2f);
        await Pair.CreateTestMap();
        var map = TestMap!.MapUid;
        EntityUid scheduler = default;
        var stageCount = 0;

        await Server.WaitPost(() =>
        {
            VerifyStormfrontTiming();
            VerifySelection();
            Assert.That(_effects.TrySetStatusEffectDuration(map, Scheduler, out var effect), Is.True);
            scheduler = effect.Value;
            stageCount = SComp<WeatherSchedulerComponent>(scheduler).Stages.Count;
        });

        // Advance the actual stage deadlines instead of assuming a fixed warning duration.
        await Server.WaitRunTicks(1);
        for (var stage = 0; stage < stageCount; stage++)
        {
            var active = false;
            var remaining = 0f;
            await Server.WaitAssertion(() =>
            {
                active = _effects.TryGetTime(map, HazardousWeather, out _);
                if (!active)
                    remaining = (float) Math.Max(0, (SComp<WeatherSchedulerComponent>(scheduler).NextUpdate - Server.Timing.CurTime).TotalSeconds);
            });
            if (active)
                break;
            await Server.WaitRunTicks(Pair.SecondsToTicks(remaining) + 2);
        }

        await Server.WaitPost(() =>
        {
            Assert.That(_effects.TryGetTime(map, HazardousWeather, out var weather), Is.True);
            Assert.That(weather.EndEffectTime, Is.EqualTo(SComp<WeatherSchedulerComponent>(scheduler).NextUpdate));
        });
    }

    private void VerifyStormfrontTiming()
    {
        var ticker = SEntMan.System<ServerGameTicker>();
        Assert.That(ticker.StartGameRule(Stormfront, out var rule), Is.True);
        var uid = rule!.Value.Owner;
        try
        {
            var scheduler = SComp<BasicStationEventSchedulerComponent>(uid);
            var initial = scheduler.TimeUntilNextEvent;
            Assert.That(initial, Is.InRange(scheduler.MinimumTimeUntilFirstEvent,
                scheduler.MinimumTimeUntilFirstEvent + scheduler.MaximumSpanUntilFirstEvent));
            SEntMan.System<BasicStationEventSchedulerSystem>().Update(5f);
            Assert.That(scheduler.TimeUntilNextEvent, Is.EqualTo(initial - 5f),
                "A doubled global event speed must not advance the stormfront clock faster.");
        }
        finally
        {
            ticker.EndGameRule(uid);
            SEntMan.DeleteEntity(uid);
        }
    }

    private void VerifySelection()
    {
        var events = SEntMan.System<EventManagerSystem>();
        EntProtoId rule = "RadiationStormRule";
        (EntProtoId, double)[] pool = [(rule, 1)];
        var prototype = Server.ProtoMan.Index(rule);
        Assert.That(prototype.TryGetComponent<StationEventComponent>(out var settings, SEntMan.ComponentFactory), Is.True);
        Assert.That(settings!.RequiredActiveJob, Is.Not.Null);
        var scaledStart = TimeSpan.FromMinutes(settings.EarliestStart / events.EventSpeedup);
        var minimumTime = scaledStart > settings.MinimumRoundTime ? scaledStart : settings.MinimumRoundTime;
        bool CanSelect(TimeSpan roundTime) => events.ListLimitedEvents(pool, roundTime, playerCount: settings.MinimumPlayers).Any();

        Assert.That(CanSelect(minimumTime), Is.False, "No connected player with the required job.");
        var session = ServerSession!;
        var previous = session.AttachedEntity;
        var body = SSpawnAtPosition("MobHuman", TestMap!.GridCoords);
        var minds = SEntMan.System<SharedMindSystem>();
        var mind = minds.CreateMind(session.UserId);
        try
        {
            minds.TransferTo(mind, body);
            SEntMan.System<SharedRoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: settings.RequiredActiveJob!.Value);
            Assert.That(session.AttachedEntity, Is.EqualTo(body));
            Assert.That(CanSelect(minimumTime - TimeSpan.FromSeconds(1)), Is.False, "Required role present before the minimum round time.");
            Assert.That(CanSelect(minimumTime), Is.True, "Required role present at the minimum round time.");
            SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            Assert.That(CanSelect(minimumTime), Is.False, "A connected but dead employee does not count.");
        }
        finally
        {
            minds.WipeMind(mind);
            Server.PlayerMan.SetAttachedEntity(session, previous);
            SEntMan.DeleteEntity(body);
        }
    }
}
