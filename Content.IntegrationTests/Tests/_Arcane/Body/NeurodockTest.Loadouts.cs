using System.Linq;
using Content.Arcane.Shared.Body.Neurodocks;
using Content.Arcane.Shared.Knowledge;
using Content.Shared.Antag;
using Content.Shared.Lathe;
using Content.Shared.Lathe.Prototypes;
using Content.Shared.Research.Prototypes;
using Content.Shared.Roles;
using Content.Trauma.Shared.Jobs;

namespace Content.IntegrationTests.Tests._Arcane.Body;

public sealed partial class NeurodockTest
{
    private static readonly EntProtoId MedicalTechfab = "MedicalTechFab";
    private static readonly ProtoId<TechnologyPrototype> ExperimentalSurgery = "ExperimentalSurgery";

    [Test]
    public async Task ResponseJobsInstallShieldedDockBeforeAnyStartingChips()
    {
        foreach (var id in new[] { "ERTMedical", "DeathSquad" })
        {
            await Server.WaitAssertion(() =>
            {
                var job = SProtoMan.Index<JobPrototype>(id);
                var body = SSpawn("MobHuman");
                foreach (var special in job.Special.Where(s => s is RoleKnowledgeSpecial or NeurodockSpecial or OrganChipsSpecial))
                    special.AfterEquip(body);
                var dock = job.Special.OfType<NeurodockSpecial>().Single().Prototype;
                var chips = job.Special.OfType<OrganChipsSpecial>().SelectMany(special => special.Chips);
                Assert.That(SPrototype(Dock(body))!.ID, Is.EqualTo(dock.Id));
                Assert.That(Chips(Dock(body)).Container.ContainedEntities.Select(chip => SPrototype(chip)!.ID),
                    Is.EquivalentTo(chips.Select(chip => chip.Id)));
            });
        }
    }

    [Test]
    public async Task AntagonistProfilesInitializeTheirDockBeforeChips()
    {
        var map = await Pair.CreateTestMap();
        foreach (var (specifier, bodyPrototype) in new[]
                 {
                     ("NukeopsMedic", "MobHuman"),
                     ("HonkopsMedic", "MobHuman"),
                     ("AbductorScientist", "MobAbductor"),
                 })
        {
            await Server.WaitAssertion(() =>
            {
                var profile = SProtoMan.Index<AntagSpecifierPrototype>(specifier).Components["SkillLoadout"];
                var overrides = new ComponentRegistry { ["SkillLoadout"] = profile };
                var body = SEntMan.SpawnAtPosition(bodyPrototype, map.GridCoords, overrides);
                var settings = (SkillLoadoutComponent) profile.Component;
                Assert.That(SPrototype(Dock(body))!.ID, Is.EqualTo(settings.Neurodock!.Value.Id));
                Assert.That(Chips(Dock(body)).Container.ContainedEntities.Select(chip => SPrototype(chip)!.ID),
                    Is.EquivalentTo(settings.Chips.Select(chip => chip.Id)));
                SDel(body);
            });
        }
    }

    [Test]
    public async Task MedicalTechfabOffersStandardImmediatelyAndExperimentalThroughLateResearch()
    {
        await Server.WaitAssertion(() =>
        {
            var lathe = (LatheComponent) SProtoMan.Index(MedicalTechfab).Components["Lathe"].Component;
            var defaults = lathe.StaticPacks.SelectMany(id => SProtoMan.Index(id).Recipes).Select(id => id.Id).ToHashSet();
            var researchable = lathe.DynamicPacks.SelectMany(id => SProtoMan.Index(id).Recipes).Select(id => id.Id).ToHashSet();
            Assert.That(defaults, Does.Contain("OrganNeurodockStandard").And.Not.Contain("OrganNeurodockExperimental"));
            Assert.That(researchable, Does.Contain("OrganNeurodockExperimental"));
            var technology = SProtoMan.Index(ExperimentalSurgery);
            Assert.That(technology.RecipeUnlocks.Select(id => id.Id), Does.Contain("OrganNeurodockExperimental"));
        });
    }
}
