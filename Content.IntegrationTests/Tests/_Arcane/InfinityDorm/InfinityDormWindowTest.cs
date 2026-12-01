// Arcane-Start: a cleared number must not send the previously selected room
using Content.Arcane.Client.InfinityDorm;
using Content.Arcane.Common.CCVar;
using Content.IntegrationTests.Fixtures;
using Robust.Client.UserInterface.Controls;
using System.Linq;
using Content.Arcane.Shared.InfinityDorm;
using Content.Server.Body.Components;
using Robust.Client.UserInterface;

namespace Content.IntegrationTests.Tests._Arcane.InfinityDorm;

[TestFixture]
public sealed class InfinityDormWindowTest : GameTest
{
    [Test]
    public async Task SimultaneousOrbWindowsReceiveTheirOwnCountReplies()
    {
        await OverrideCVar(Side.Server, ArcaneCVars.InfinityDormsEnabled, true);
        var map = await Pair.CreateTestMap();
        var previous = ServerSession!.AttachedEntity;
        EntityUid actor = default, first = default, second = default;
        try
        {
            await Server.WaitPost(() =>
            {
                actor = SSpawnAtPosition("MobHuman", map.GridCoords);
                SEntMan.RemoveComponent<RespiratorComponent>(actor);
                Server.PlayerMan.SetAttachedEntity(ServerSession, actor, out _, true);
                first = SSpawnAtPosition("InfinityDormTeleporter", map.GridCoords);
                second = SSpawnAtPosition("InfinityDormTeleporter", map.GridCoords);
                var dorm = SSpawnAtPosition(null, map.GridCoords);
                SEntMan.AddComponent<InfinityDormComponent>(dorm).Creator = actor;
            });
            await Pair.RunTicksSync(30);
            await Server.WaitAssertion(() =>
            {
                var ui = Server.System<SharedUserInterfaceSystem>();
                Assert.That(ui.TryOpenUi(first, InfinityDormTeleporterUiKey.Key, actor), Is.True);
                Assert.That(ui.TryOpenUi(second, InfinityDormTeleporterUiKey.Key, actor), Is.True);
            });
            await Pair.RunTicksSync(60);
            await Client.WaitAssertion(() =>
            {
                var windows = Windows();
                Assert.That(windows, Has.Length.EqualTo(2));
                foreach (var window in windows)
                    Assert.That(window.FindControl<Label>("RoomsAvailable").Text, Does.StartWith("1/"));
                foreach (var window in windows)
                    window.Close();
            });
            await Pair.RunTicksSync(10);
        }
        finally
        {
            await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession, previous));
        }
    }

    private InfinityDormTeleporterWindow[] Windows() => Client.Resolve<IUserInterfaceManager>()
        .AllRoots.SelectMany(Descendants).OfType<InfinityDormTeleporterWindow>().Where(w => w.IsOpen).ToArray();

    private static IEnumerable<Control> Descendants(Control parent)
    {
        foreach (var child in parent.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}
// Arcane-End
