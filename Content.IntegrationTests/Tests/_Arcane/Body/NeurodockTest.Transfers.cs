using Content.Arcane.Shared.Knowledge;
using Content.Goobstation.Shared.Autosurgeon;
using Content.Shared.Buckle;
using Content.Shared.Body;
using Content.Trauma.Common.Knowledge.Components;
using Content.Trauma.Shared.Body.Chips;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    [Test]
    public async Task TransplantedBrainUsesTheNewBodyDockAndKeepsItsOwnMentalBonuses()
    {
        await Server.WaitAssertion(() =>
        {
            var a = SSpawn("MobHuman");
            var b = SSpawn("MobHuman");
            var brainA = _knowledge.GetContainer(a)!.Value;
            var brainB = _knowledge.GetContainer(b)!.Value;
            _knowledge.EnsureKnowledge(brainA, Shooting, 2);
            Server.System<SkillModifierSystem>().SetRoleBonuses(a, new() { [Shooting] = 1 },
                new() { [SkillChipDebuffCategory.Medical] = 0.5f });
            var chipA = Install(a, "SkillChipShootingT3");
            var chipB = Install(b, "SkillChipFirstAidT2");
            var dockA = Dock(a);
            var dockB = Dock(b);
            Assert.That(_body.RemoveOrgan(a, brainA.Owner), Is.True);
            Assert.That(_knowledge.GetKnowledge(brainA, Shooting)!.Value.Comp.TemporaryLevel, Is.Zero);
            Assert.That(_body.RemoveOrgan(b, brainB.Owner), Is.True);
            Assert.That(_body.InsertOrgan(b, brainA.Owner), Is.True);
            var shooting = _knowledge.GetKnowledge(brainA, Shooting)!.Value.Comp;
            Assert.That(_knowledge.GetContainer(b)?.Owner, Is.EqualTo(brainA.Owner));
            Assert.That(shooting.LearnedLevel, Is.EqualTo(2));
            Assert.That(shooting.RoleBonus, Is.EqualTo(1));
            Assert.That(shooting.TemporaryLevel, Is.EqualTo(-1));
            Assert.That(Chips(dockA).Container.ContainedEntities, Does.Contain(chipA));
            Assert.That(Chips(dockB).Container.ContainedEntities, Does.Contain(chipB));
            Assert.That(_body.RemoveOrgan(b, dockB), Is.True);
            Assert.That(shooting.TemporaryLevel, Is.Zero);
            Assert.That(_body.RemoveOrgan(a, dockA), Is.True);
            Assert.That(_body.InsertOrgan(b, dockA), Is.True);
            Assert.That(shooting.TemporaryLevel, Is.EqualTo(3));
        });
    }

    [TestCase("MobHuman")]
    [TestCase("MobSlimePerson")]
    public async Task RealUplinkAutosurgeonInstallsShieldedDockAndEjectsOccupiedDockIntact(string prototype)
    {
        var map = await Pair.CreateTestMap();
        EntityUid body = default, oldDock = default, chip = default, autosurgeon = default;
        await Server.WaitAssertion(() =>
        {
            body = SSpawnAtPosition(prototype, map.GridCoords);
            oldDock = Dock(body);
            chip = Install(body, "SkillChipShootingT2");
            autosurgeon = SSpawnAtPosition("AutosurgeonNeurodockShielded", map.GridCoords);
            SComp<AutoSurgeonComponent>(autosurgeon).DoAfterTime = TimeSpan.FromSeconds(0.1);
            Assert.That(Server.System<SharedBuckleSystem>().TryBuckle(body, null, autosurgeon), Is.True);
        });
        await Pair.RunTicksSync(30);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<AutoSurgeonComponent>(autosurgeon).Used, Is.True);
            Assert.That(SComp<MetaDataComponent>(Dock(body)).EntityPrototype!.ID, Is.EqualTo("OrganNeurodockShielded"));
            Assert.That(Chips(Dock(body)).Limit, Is.EqualTo(3));
            Assert.That(Chips(Dock(body)).Container.Count, Is.Zero);
            Assert.That(_body.GetBody(oldDock), Is.Null);
            Assert.That(Chips(oldDock).Container.ContainedEntities, Does.Contain(chip));
            Assert.That(Bonus(body), Is.Zero);
        });
    }
}
