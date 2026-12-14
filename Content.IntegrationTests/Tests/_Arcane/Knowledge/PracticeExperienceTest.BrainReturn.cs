using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Content.Arcane.Shared.Knowledge;
using Content.Medical.Shared.Body;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Trauma.Common.Knowledge.Components;

namespace Content.IntegrationTests.Tests._Arcane.Knowledge;

public sealed partial class PracticeExperienceTest
{
    [Test]
    public async Task ReinsertedBrainOverridesTemporaryBodyKnowledge()
    {
        var stopwatch = Stopwatch.StartNew();
        EntityUid patient = default, mind = default, brain = default, head = default;
        bool removed = false, inserted = false;
        EntityUid? selectedBrain = null;
        Dictionary<EntProtoId, int> expected = null!, actual = null!;
        try
        {
            await Server.WaitPost(() =>
            {
                patient = SSpawn(Human);
                brain = _knowledge.GetContainer(patient)!.Value.Owner;
                head = _body.GetOrgan(patient, "Head")!.Value;
                foreach (var id in SkillModifierSystem.MainSkills)
                    Learn(patient, id, 2);
                _modifiers.SetRoleBonuses(patient, new() { [Shooting] = 1 }, new());
                mind = _minds.CreateMind(null, "brain reinsertion skill test");
                _minds.TransferTo(mind, patient);
                expected = SkillModifierSystem.MainSkills.ToDictionary(id => id, id => _knowledge.GetKnowledgeLevel(patient, id));
                SEntMan.EnsureComponent<KnowledgeContainerComponent>(patient);
                _modifiers.RecomputeChipModifiers(patient);
                selectedBrain = _knowledge.GetContainer(patient)?.Owner;
                actual = SkillModifierSystem.MainSkills.ToDictionary(id => id, id => _knowledge.GetKnowledgeLevel(patient, id));
            });
            Assert.Multiple(() =>
            {
                Assert.That(selectedBrain, Is.EqualTo(brain), "A temporary body container must not hide the linked brain");
                Assert.That(actual, Is.EquivalentTo(expected));
            });
            await Server.WaitPost(() =>
            {
                SEntMan.RemoveComponent<KnowledgeContainerComponent>(patient);
                _modifiers.RecomputeChipModifiers(patient);
                SEntMan.System<MobStateSystem>().ChangeMobState(patient, MobState.Dead);
                removed = _body.RemoveOrgan(patient, brain);
                _knowledge.EnsureKnowledgeContainer(patient);
            });
            Assert.That(removed, Is.True);
            await Server.WaitPost(() =>
            {
                inserted = SEntMan.System<BodyPartSystem>().InsertOrgan(head, brain);
                selectedBrain = _knowledge.GetContainer(patient)?.Owner;
                actual = SkillModifierSystem.MainSkills.ToDictionary(id => id, id => _knowledge.GetKnowledgeLevel(patient, id));
            });
            Assert.That(inserted, Is.True);
            Assert.That(selectedBrain, Is.EqualTo(brain), "Knowledge must come from the returned brain");
            Assert.That(actual, Is.EquivalentTo(expected));
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (mind.IsValid() && !SDeleted(mind))
                {
                    _minds.WipeMind(mind);
                    SDel(mind);
                }
                if (patient.IsValid())
                    SDel(patient);
                if (brain.IsValid() && !SDeleted(brain))
                    SDel(brain);
            });
            TestContext.Out.WriteLine($"Brain fallback regression body milliseconds: {stopwatch.ElapsedMilliseconds}");
        }
    }
}
