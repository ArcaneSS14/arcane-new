#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Medical.Shared.Surgery;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.GameTicking;
using Content.Shared.Body;
using Content.Shared.Station.Systems;
using Content.Trauma.Shared.Body.Chips;
using Content.Trauma.Shared.Medical;
// Arcane-Start
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;
// Arcane-End

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ProfileVisitorPortTest : GameTest
{
    public override async Task DoTeardown()
    {
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.Message);
        TestContext.Out.WriteLine(TestContext.CurrentContext.Result.StackTrace);
        await base.DoTeardown();
    }

    [Test]
    public async Task ProfileDoctorKeepsNativeJobSpecialsAndBananaClownKeepsItsJob()
    {
        var map = await Pair.CreateTestMap();
        var previous = ServerSession!.AttachedEntity;
        EntityUid placeholder = default, control = default;
        // Arcane-Start: exercise brain chips with a species that has a brain.
        var preferencesManager = Server.ResolveDependency<IServerPreferencesManager>();
        var user = ServerSession.UserId;
        var preferences = preferencesManager.GetPreferences(user);
        var slot = preferences.SelectedCharacterIndex;
        var previousProfile = preferences.Characters[slot];
        async Task SetProfileAsync(Func<HumanoidCharacterProfile> createProfile)
        {
            // WaitPost accepts Action. Start the update on the server thread, then await it on the test thread.
            Task? update = null;
            await Server.WaitPost(() => { update = preferencesManager.SetProfile(user, slot, createProfile()); });
            await update!;
        }
        // Arcane-End
        try
        {
            await SetProfileAsync(() => HumanoidCharacterProfile.DefaultWithSpecies("Human")); // Arcane
            await Server.WaitAssertion(() =>
            {
                var profile = Server.System<ServerGameTicker>().GetPlayerProfile(ServerSession);
                control = Server.System<StationSpawningSystem>().SpawnPlayerMob(
                    map.GridCoords, "MedicalDoctor", profile, null);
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
                var expectedSkills = Skills(control);
                var actualSkills = Skills(body.Value);
                TestContext.Out.WriteLine($"Native skills=[{string.Join(",", expectedSkills)}]; visitor skills=[{string.Join(",", actualSkills)}]");
                Assert.That(expectedSkills, Is.Not.Empty);
                Assert.That(actualSkills, Is.EquivalentTo(expectedSkills));
                var banana = SSpawnAtPosition("RandomHumanoidClownTroupeBanana", map.GridCoords);
                Assert.That(SComp<GhostRoleComponent>(banana).JobProto?.Id, Is.EqualTo("Clown"));
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession, previous));
            await SetProfileAsync(() => previousProfile); // Arcane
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
