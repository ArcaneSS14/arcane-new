// Arcane-Start
using Content.Factory.Common.Construction;
using Content.Trauma.Common.CCVar;

namespace Content.IntegrationTests.Tests._Trauma;

public sealed partial class KnowledgeTest
{
    private static readonly EntProtoId Metalworking = "MetalworkingKnowledge";

    [Test]
    public async Task CardboardConstructionDoesNotTrainMetalworking()
    {
        await Server.WaitAssertion(() =>
        {
            var oldSkills = Server.CfgMan.GetCVar(TraumaCVars.SkillsEnabled);
            var oldGain = Server.CfgMan.GetCVar(TraumaCVars.SkillGain);
            EntityUid human = default;
            EntityUid box = default;
            EntityUid crate = default;
            try
            {
                Server.CfgMan.SetCVar(TraumaCVars.SkillsEnabled, true);
                Server.CfgMan.SetCVar(TraumaCVars.SkillGain, true);
                human = SSpawn(Human);
                box = SSpawn("BoxCardboard");
                crate = SSpawn("CrateGenericSteel");
                var brain = _knowledge.GetContainer(human)!.Value;
                var skill = _knowledge.EnsureKnowledge(brain, Metalworking, popup: false)!.Value;
                skill.Comp.ExperienceCost = int.MaxValue;
                var initial = skill.Comp.Experience;

                // This is the completion event emitted by both item and structure construction.
                var cardboard = new ConstructedEvent(box, "BoxCardboard");
                SEntMan.EventBus.RaiseLocalEvent(human, ref cardboard);
                Assert.That(skill.Comp.Experience, Is.EqualTo(initial));

                var steel = new ConstructedEvent(crate, "CrateGenericSteel");
                SEntMan.EventBus.RaiseLocalEvent(human, ref steel);
                Assert.That(skill.Comp.Experience, Is.GreaterThan(initial),
                    "The same completion path must still train metalworking for steel crates.");
            }
            finally
            {
                if (SEntMan.EntityExists(human))
                    SDel(human);
                if (SEntMan.EntityExists(box))
                    SDel(box);
                if (SEntMan.EntityExists(crate))
                    SDel(crate);
                Server.CfgMan.SetCVar(TraumaCVars.SkillsEnabled, oldSkills);
                Server.CfgMan.SetCVar(TraumaCVars.SkillGain, oldGain);
            }
        });
    }
}
// Arcane-End
