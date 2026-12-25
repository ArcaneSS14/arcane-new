using Content.Shared.Power;

namespace Content.IntegrationTests.Tests._Arcane;

[TestFixture]
public sealed class PowerMonitoringFocusTest : GameTest
{
    [Test]
    public async Task FocusStaysOnTheConsoleGrid()
    {
        var localMap = await Pair.CreateTestMap();
        var otherMap = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var console = SEntMan.SpawnEntity("ComputerPowerMonitoring", localMap.GridCoords);
            var local = SEntMan.SpawnEntity("GeneratorBasic", localMap.GridCoords);
            var remote = SEntMan.SpawnEntity("GeneratorBasic", otherMap.GridCoords);
            var component = SComp<PowerMonitoringConsoleComponent>(console);
            Assert.That(SComp<TransformComponent>(local).Anchored, Is.True);
            Assert.That(SComp<TransformComponent>(remote).Anchored, Is.True);

            SEntMan.EventBus.RaiseLocalEvent(console, new PowerMonitoringConsoleMessage(SEntMan.GetNetEntity(local), PowerMonitoringConsoleGroup.Generator));
            Assert.That(component.Focus, Is.EqualTo(local));

            // Switching tabs can retain the selected device from another group.
            SEntMan.EventBus.RaiseLocalEvent(console, new PowerMonitoringConsoleMessage(SEntMan.GetNetEntity(local), PowerMonitoringConsoleGroup.Consumer));
            Assert.That(component.Focus, Is.EqualTo(local));
            Assert.That(component.FocusGroup, Is.EqualTo(PowerMonitoringConsoleGroup.Consumer));

            SEntMan.EventBus.RaiseLocalEvent(console, new PowerMonitoringConsoleMessage(SEntMan.GetNetEntity(remote), PowerMonitoringConsoleGroup.Generator));
            Assert.That(component.Focus, Is.Null);
        });
    }
}
