// Arcane-Start
using Content.Arcane.Shared.Body.Part;
using Content.Arcane.Shared.ERP;
using Content.Arcane.Shared.ErpPanel.Requirements;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class ArcaneInteractionPortTest : GameTest
{
    private static readonly ProtoId<TagPrototype> Skirt = "Skirt";

    [Test]
    public async Task PlayerPreferencesOnlyApplyToAllowedSpecies()
    {
        var map = await Pair.CreateTestMap();
        EntityUid? previous = null;
        try
        {
            await Server.WaitAssertion(() =>
            {
                previous = ServerSession!.AttachedEntity;
                var monkey = SSpawnAtPosition("MobMonkey", map.GridCoords);
                var human = SSpawnAtPosition("MobHuman", map.GridCoords);
                var xeno = SSpawnAtPosition("MobHumanoidXeno", map.GridCoords);
                var ipc = SSpawnAtPosition("MobIPC", map.GridCoords);
                Assert.That(SEntMan.HasComponent<HumanoidProfileComponent>(monkey), Is.True);
                Assert.That(SEntMan.HasComponent<ErpAllowedComponent>(monkey), Is.False);
                Assert.That(SEntMan.HasComponent<ErpAllowedComponent>(human), Is.True);
                Assert.That(SEntMan.HasComponent<ErpAllowedComponent>(xeno), Is.True);
                Assert.That(SEntMan.HasComponent<ErpAllowedComponent>(ipc), Is.True);

                Server.PlayerMan.SetAttachedEntity(ServerSession, monkey);
                Assert.That(SEntMan.HasComponent<ErpStatusComponent>(monkey), Is.False);
                Assert.That(SEntMan.HasComponent<ArousalComponent>(monkey), Is.False);

                Server.PlayerMan.SetAttachedEntity(ServerSession, human);
                Assert.That(SEntMan.HasComponent<ErpStatusComponent>(human), Is.True);
                Assert.That(SEntMan.HasComponent<ArousalComponent>(human), Is.True);

                Server.PlayerMan.SetAttachedEntity(ServerSession, xeno);
                Assert.That(SEntMan.HasComponent<ErpStatusComponent>(xeno), Is.True);
            });
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, previous));
        }
    }
}
// Arcane-End
