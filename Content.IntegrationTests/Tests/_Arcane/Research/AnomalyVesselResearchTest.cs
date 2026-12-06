// Arcane-Start
#nullable enable
using System.Linq;
using Content.Server.Anomaly;
using Content.Server.Anomaly.Components;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Server.Research.Systems;
using Content.Shared.Interaction;
using Content.Shared.Research.Components;

namespace Content.IntegrationTests.Tests._Arcane.Research;

[TestOf(typeof(ResearchSystem))]
public sealed class AnomalyVesselResearchTest : GameTest
{
    [TestCase("none")]
    [TestCase("same-grid")]
    [TestCase("foreign-grid-powered")]
    [TestCase("foreign-grid-unpowered")]
    public async Task BoundVesselCreditsOnlyTheSelectedGridsNetwork(string earlierServer)
    {
        var localMap = await Pair.CreateTestMap();
        var otherMap = await Pair.CreateTestMap();
        var research = Server.System<ResearchSystem>();
        var power = Server.System<PowerReceiverSystem>();
        EntityUid? earlier = null;
        EntityUid local = default;
        EntityUid vessel = default;
        EntityUid anomaly = default;
        EntityUid user = default;
        EntityUid scanner = default;
        var expectedRate = 0;
        var beforePoints = 0;
        var rateDelta = 0;
        var peerRateDelta = 0;
        var actualPoints = 0;
        var connected = false;
        EntityUid? actualServer = null;
        var authority = default(EntityUid);

        await Server.WaitPost(() =>
        {
            if (earlierServer != "none")
            {
                earlier = SSpawnAtPosition("ResearchAndDevelopmentServer",
                    earlierServer == "same-grid" ? localMap.GridCoords : otherMap.GridCoords);
                if (earlierServer != "foreign-grid-unpowered")
                    power.SetNeedsPower(earlier.Value, false);
            }

            local = SSpawnAtPosition("ResearchAndDevelopmentServer", localMap.GridCoords);
            vessel = SSpawnAtPosition("MachineAnomalyVessel", localMap.GridCoords);
            anomaly = SSpawnAtPosition("AnomalyGravity", localMap.GridCoords);
            user = SSpawnAtPosition("MobHuman", localMap.GridCoords);
            scanner = SSpawnAtPosition("AnomalyScanner", localMap.GridCoords);
            power.SetNeedsPower(local, false);
            power.SetNeedsPower(vessel, false);
            authority = earlierServer == "same-grid" && earlier is { } sameGrid ? sameGrid : local;
        });

        await Pair.RunTicksSync(10);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<ApcPowerReceiverComponent>(local).Powered, Is.True);
            Assert.That(SComp<ApcPowerReceiverComponent>(vessel).Powered, Is.True);
            if (earlier is { } peer)
                Assert.That(SComp<ApcPowerReceiverComponent>(peer).Powered, Is.EqualTo(earlierServer != "foreign-grid-unpowered"));

            var discoverable = research.GetServers(vessel).Select(s => s.Owner).ToArray();
            Assert.That(discoverable, Does.Contain(local));
            if (earlier is { } foreign && earlierServer.StartsWith("foreign", StringComparison.Ordinal))
                Assert.That(discoverable, Does.Not.Contain(foreign));

            // Exercise the same directed messages as choosing an R&D server and using a scanned item.
            SEntMan.EventBus.RaiseLocalEvent(vessel, new ResearchClientServerSelectedMessage(SComp<ResearchServerComponent>(local).Id)
            {
                Actor = user,
            });
            var beforeRate = GeneralRate(research, authority);
            var otherRate = earlier is { } other ? GeneralRate(research, other) : 0;
            Server.System<AnomalyScannerSystem>().UpdateScannerWithNewAnomaly(scanner, anomaly);
            SEntMan.EventBus.RaiseLocalEvent(vessel, new InteractUsingEvent(user, scanner, vessel, localMap.GridCoords));

            Assert.That(SComp<AnomalyVesselComponent>(vessel).Anomaly, Is.EqualTo(anomaly));
            expectedRate = Server.System<AnomalySystem>().GetAnomalyPointValue(anomaly);
            Assert.That(expectedRate, Is.GreaterThan(0));
            beforePoints = SComp<ResearchServerComponent>(authority).Points;
            rateDelta = GeneralRate(research, authority) - beforeRate;
            if (earlier is { } peerServer && peerServer != authority)
                peerRateDelta = GeneralRate(research, peerServer) - otherRate;
        });

        await Pair.RunTicksSync(125);

        await Server.WaitPost(() =>
        {
            connected = research.TryGetClientServer(vessel, out actualServer, out _);
            actualPoints = SComp<ResearchServerComponent>(authority).Points;
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rateDelta, Is.EqualTo(expectedRate), "Local network rate delta");
            if (earlier is { } other && other != authority)
                Assert.That(peerRateDelta, Is.Zero, "Foreign network rate delta");
            Assert.That(connected, Is.True);
            Assert.That(actualServer, Is.EqualTo(authority));
            Assert.That(actualPoints, Is.GreaterThanOrEqualTo(beforePoints + expectedRate));
        }
    }

    private static int GeneralRate(ResearchSystem research, EntityUid server)
    {
        return research.GetPointGenerationPerSecond(server)
            .Where(amount => amount.Type == "General")
            .Sum(amount => amount.Amount);
    }
}
// Arcane-End
