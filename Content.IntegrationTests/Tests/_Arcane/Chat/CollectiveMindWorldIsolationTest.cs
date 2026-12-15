using Content.IntegrationTests.Fixtures;
using Content.Trauma.Common.CollectiveMind;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Chat;

public sealed class CollectiveMindWorldIsolationTest : GameTest
{
    private static readonly ProtoId<CollectiveMindPrototype> Channel = "HumanoidXenomind";

    public override PoolSettings PoolSettings => new() { Connected = false, Fresh = true, Destructive = true };

    [Test]
    public async Task AssignsIndependentNumbersInEachWorld()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(JoinChannel(SEntMan), Is.EqualTo(1));
            Assert.That(JoinChannel(SEntMan), Is.EqualTo(2));
        });

        await using var other = await PoolManager.GetServerClient(PoolSettings);
        await other.Server.WaitAssertion(() => Assert.That(JoinChannel(other.Server.EntMan), Is.EqualTo(1)));
        await other.CleanReturnAsync();

        await Server.WaitAssertion(() => Assert.That(JoinChannel(SEntMan), Is.EqualTo(3)));
    }

    private static int JoinChannel(IEntityManager entityManager)
    {
        var collective = new CollectiveMindComponent();
        collective.Channels.Add(Channel);
        entityManager.System<CollectiveMindUpdateSystem>().UpdateCollectiveMind(EntityUid.Invalid, collective);
        return collective.Minds[Channel.Id];
    }
}
