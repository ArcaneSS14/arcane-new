using Content.Shared.Body;
using Content.Shared.Emp;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task RealAreaEmpReachesTheContainedDockAndRestoresBonusesAfterExpiry(bool extract)
    {
        var map = await Pair.CreateTestMap();
        EntityUid body = default, dock = default, chip = default;
        await Server.WaitAssertion(() =>
        {
            body = SSpawnAtPosition("MobHuman", map.GridCoords);
            dock = _docks.SetStartingDock(body, Experimental)!.Value;
            chip = Install(body, "SkillChipShootingT3");
            Assert.That(Bonus(body), Is.EqualTo(3));
            _emp.EmpPulse(map.GridCoords, 2f, 1000f, TimeSpan.FromSeconds(3));
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(dock), Is.True);
            Assert.That(Bonus(body), Is.Zero);
        });
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            // Repeated pulses extend the ordinary EMP component's lifetime.
            _emp.EmpPulse(map.GridCoords, 2f, 1000f, TimeSpan.FromSeconds(3));
            if (extract)
            {
                Assert.That(_body.RemoveOrgan(body, dock), Is.True);
                Assert.That(Chips(dock).Container.ContainedEntities, Does.Contain(chip));
                Assert.That(_body.InsertOrgan(body, dock), Is.True);
                Assert.That(Bonus(body), Is.Zero);
            }
        });
        await Pair.RunTicksSync(40);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(dock), Is.True);
            Assert.That(Bonus(body), Is.Zero);
        });
        await Pair.RunTicksSync(65);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(dock), Is.False);
            Assert.That(Bonus(body), Is.EqualTo(3));
            Assert.That(Chips(dock).Container.ContainedEntities, Does.Contain(chip));
        });
    }

    [TestCase("OrganNeurodockStandard")]
    [TestCase("OrganNeurodockShielded")]
    [TestCase("OrganNeurodockAbductor")]
    public async Task OtherDockVariantsIgnoreRealAreaEmp(string prototype)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var body = SSpawnAtPosition("MobAbductor", map.GridCoords);
            var dock = _docks.SetStartingDock(body, prototype)!.Value;
            Install(body, "SkillChipShootingT3");
            _emp.EmpPulse(map.GridCoords, 2f, 1000f, TimeSpan.FromSeconds(1));
            Assert.That(SEntMan.HasComponent<EmpDisabledComponent>(dock), Is.False);
            Assert.That(Bonus(body), Is.EqualTo(3));
        });
    }
}
