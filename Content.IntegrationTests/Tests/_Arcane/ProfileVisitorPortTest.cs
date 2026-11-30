// Arcane-Start
#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Medical.Shared.Surgery;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Humanoid.Systems;
using Content.Shared.Body;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Medical;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ProfileVisitorPortTest : GameTest
{
    [Test]
    public async Task ProfileDoctorKeepsNativeJobSpecialsAndBananaClownKeepsItsJob()
    {
        var map = await Pair.CreateTestMap();
        var previous = ServerSession!.AttachedEntity;
        EntityUid placeholder = default, control = default;
        try
        {
            await Server.WaitAssertion(() =>
            {
                control = Server.System<RandomHumanoidSystem>().SpawnRandomHumanoid(
                    "VisitorMedicalDoctor", map.GridCoords, "Visitor job control");
                placeholder = SSpawnAtPosition("RandomHumanoidVisitorMedicalDoctor", map.GridCoords);
                Assert.That(Server.System<GhostRoleSystem>().Takeover(ServerSession,
                    SComp<GhostRoleComponent>(placeholder).Identifier), Is.True);
            });
            await Pair.RunTicksSync(5);
            await Server.WaitAssertion(() =>
            {
                var body = ServerSession.AttachedEntity;
                Assert.That(body, Is.Not.Null.And.Not.EqualTo(placeholder));
                Assert.That(SEntMan.Deleted(placeholder), Is.True);
                Assert.That(SComp<SurgerySpeedModifierComponent>(body!.Value).SpeedModifier,
                    Is.EqualTo(SComp<SurgerySpeedModifierComponent>(control).SpeedModifier));
                var expected = SComp<CPRTrainingComponent>(control);
                var actual = SComp<CPRTrainingComponent>(body.Value);
                Assert.That((actual.ReviveChance, actual.InhaleChance),
                    Is.EqualTo((expected.ReviveChance, expected.InhaleChance)));
                Assert.That(Skills(body.Value), Is.EquivalentTo(Skills(control)));
                Assert.That(Skills(body.Value), Has.Length.EqualTo(3));
                var banana = SSpawnAtPosition("RandomHumanoidClownTroupeBanana", map.GridCoords);
                Assert.That(SComp<GhostRoleComponent>(banana).JobProto?.Id, Is.EqualTo("Clown"));
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession, previous));
        }
    }

    private string?[] Skills(EntityUid body)
    {
        var brain = Server.System<BodySystem>().GetOrgan(body, "Brain");
        Assert.That(brain, Is.Not.Null);
        return SComp<OrganChipContainerComponent>(brain!.Value).Container.ContainedEntities
            .Select(chip => SComp<MetaDataComponent>(chip).EntityPrototype?.ID).ToArray();
    }
}
// Arcane-End
