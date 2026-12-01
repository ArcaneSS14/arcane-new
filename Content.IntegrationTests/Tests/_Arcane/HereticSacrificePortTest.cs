#nullable enable
using Content.Arcane.Common.Antagonists;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Mind;
using Content.Trauma.Server.Heretic.Systems;
using Content.Trauma.Shared.Heretic.Components;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class HereticSacrificePortTest : GameTest
{
    [Test]
    public async Task PreservedSacrificesLeaveTheActiveTargetList()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var victim = SSpawnAtPosition("MobHuman", map.GridCoords);
            var minds = Server.System<SharedMindSystem>();
            var mind = minds.CreateMind(null, "Target lifecycle");
            var heretic = SEntMan.EnsureComponent<HereticComponent>(mind.Owner);
            heretic.SacrificeTargets.Add(new SacrificeTargetData
                { Entity = SEntMan.GetNetEntity(victim), Name = "Victim" });
            var system = Server.System<HereticSystem>();
            system.UpdateHereticTargets((mind.Owner, heretic, mind.Comp));
            Assert.That(heretic.SacrificeTargets, Has.Count.EqualTo(1));
            SEntMan.EnsureComponent<HereticSacrificedComponent>(victim);
            system.UpdateHereticTargets((mind.Owner, heretic, mind.Comp));
            Assert.That(heretic.SacrificeTargets, Is.Empty);
            minds.WipeMind(mind.Owner);
            SEntMan.DeleteEntity(mind.Owner);
        });
    }
}
