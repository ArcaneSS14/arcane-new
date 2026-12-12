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

    [TestCase("ERTLeader")]
    [TestCase("ERTChaplain")]
    [TestCase("ERTEngineer")]
    [TestCase("ERTSecurity")]
    [TestCase("ERTMedical")]
    [TestCase("ERTJanitor")]
    [TestCase("CBURN")]
    [TestCase("DeathSquad")]
    public async Task ResponseJobsInstallShieldedDockBeforeAnyStartingChips(string id)
    {
        await Server.WaitAssertion(() =>
        {
            var job = SProtoMan.Index<JobPrototype>(id);
            var body = SSpawn("MobHuman");
            foreach (var special in job.Special.Where(s => s is RoleKnowledgeSpecial or NeurodockSpecial or OrganChipsSpecial))
                special.AfterEquip(body);
            Assert.That(SComp<MetaDataComponent>(Dock(body)).EntityPrototype!.ID, Is.EqualTo(Shielded.Id));
            Assert.That(Chips(Dock(body)).Limit, Is.EqualTo(3));
            Assert.That(Chips(Dock(body)).Container.Count, Is.EqualTo(id == "DeathSquad" ? 0 : 3));
        });
    }

    [TestCase("SpaceNinja", "MobHuman", "OrganNeurodockShielded", 3)]
    [TestCase("NukeopsOperative", "MobHuman", "OrganNeurodockShielded", 0)]
    [TestCase("NukeopsCommander", "MobHuman", "OrganNeurodockShielded", 0)]
    [TestCase("LoneOp", "MobHuman", "OrganNeurodockShielded", 0)]
    [TestCase("NukeopsMedic", "MobHuman", "OrganNeurodockShielded", 1)]
    [TestCase("HonkopsOperative", "MobHuman", "OrganNeurodockShielded", 1)]
    [TestCase("HonkopsCommander", "MobHuman", "OrganNeurodockShielded", 1)]
    [TestCase("HonkopsMedic", "MobHuman", "OrganNeurodockShielded", 2)]
    [TestCase("Wizard", "MobHuman", "OrganNeurodockShielded", 0)]
    [TestCase("Contractor", "MobHuman", "OrganNeurodockShielded", 0)]
    [TestCase("PirateCaptain", "MobHuman", "OrganNeurodockShielded", 3)]
    [TestCase("AbductorScientist", "MobAbductor", "OrganNeurodockAbductor", 3)]
    [TestCase("AbductorAgent", "MobAbductor", "OrganNeurodockAbductor", 3)]
    [TestCase("LoneAbductor", "MobAbductor", "OrganNeurodockAbductor", 3)]
    public async Task AntagonistProfilesInitializeTheirDockBeforeChips(string specifier, string bodyPrototype, string dockPrototype, int count)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var profile = SProtoMan.Index<AntagSpecifierPrototype>(specifier).Components["SkillLoadout"];
            var overrides = new ComponentRegistry { ["SkillLoadout"] = profile };
            var body = SEntMan.SpawnAtPosition(bodyPrototype, map.GridCoords, overrides);
            Assert.That(SComp<SkillLoadoutComponent>(body).Neurodock?.Id, Is.EqualTo(dockPrototype));
            Assert.That(SComp<MetaDataComponent>(Dock(body)).EntityPrototype!.ID, Is.EqualTo(dockPrototype));
            Assert.That(Chips(Dock(body)).Limit, Is.EqualTo(3));
            Assert.That(Chips(Dock(body)).Container.Count, Is.EqualTo(count));
            SDel(body);
        });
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
            Assert.That(technology.Tier, Is.EqualTo(3));
            Assert.That(technology.RecipeUnlocks.Select(id => id.Id), Does.Contain("OrganNeurodockExperimental"));
        });
    }
}
