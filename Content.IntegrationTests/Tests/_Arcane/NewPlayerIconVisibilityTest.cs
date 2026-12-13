using Content.Client.StatusIcon;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.NewPlayer;
using Content.Shared.StatusIcon;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class NewPlayerIconVisibilityTest : InteractionTest
{
    private static readonly ProtoId<StatusIconPrototype> NewcomerIcon = "NewPlayerIcon";

    protected override string PlayerPrototype => "MobHuman";
    public override PoolSettings PoolSettings => new() { Connected = true, DummyTicker = false, Dirty = true };

    [Test]
    public async Task NewcomerIconIsUnshadedAndStopsAtReturnToBody()
    {
        EntityUid observer = default;
        NetEntity target = default;
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            observer = SEntMan.SpawnAttachedTo("MobObserver", coords);
            SEntMan.EnsureComponent<ShowNewPlayerIconComponent>(observer);
            var newcomer = SEntMan.SpawnAttachedTo("MobHuman", coords);
            SEntMan.EnsureComponent<NewPlayerIconComponent>(newcomer);
            target = SEntMan.GetNetEntity(newcomer);
            SEntMan.EnsureComponent<ShowNewPlayerIconComponent>(SPlayer);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, observer);
        });
        await Pair.RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var icon = CProtoMan.Index(NewcomerIcon);
            Assert.That(icon.IsShaded, Is.False);
            Assert.That(HasVisibleIcon(CEntMan.GetEntity(target), icon), Is.True);
        });

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, SPlayer));
        await Pair.RunTicksSync(10);

        await Client.WaitAssertion(() =>
        {
            var icon = CProtoMan.Index(NewcomerIcon);
            Assert.That(HasVisibleIcon(CEntMan.GetEntity(target), icon), Is.False);
            Assert.That(IsVisible(CPlayer, icon), Is.False, "The owner must not bypass the ghost-only filter.");
        });
    }

    private bool HasVisibleIcon(EntityUid uid, StatusIconData icon)
        => CEntMan.System<StatusIconSystem>().GetStatusIcons(uid).Contains(icon) && IsVisible(uid, icon);

    private bool IsVisible(EntityUid uid, StatusIconData icon)
        => CEntMan.System<StatusIconSystem>().IsVisible((uid, CEntMan.GetComponent<MetaDataComponent>(uid)), icon);
}
