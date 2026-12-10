using System.Linq;
using Content.Arcane.Client.Chat.RpBinder;
using Content.Client.CharacterInfo;
using Content.Client.Options.UI;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.CharacterInfo;

namespace Content.IntegrationTests.Tests._Arcane.Emotes;

public sealed class RpBinderCharacterInfoTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task OptionsIncludeTheArcaneBinderTab()
    {
        await Client.WaitAssertion(() =>
        {
            using var options = new OptionsMenu();
            Assert.That(options.Tabs.Children.OfType<RpBinderOptionsTab>().Count(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task CharacterInfoIgnoresRepliesForDeletedOrPreviousBodies()
    {
        var deleted = await Spawn("InteractionTestMob", PlayerCoords);
        var previous = await Spawn("InteractionTestMob", PlayerCoords);
        await RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(CEntMan.TryGetEntity(deleted, out _), Is.True));
        await Server.WaitPost(() => SEntMan.DeleteEntity(ToServer(deleted)));
        await RunUntilSynced();

        const string deletedReply = "Deleted character";
        const string previousReply = "Previous character";
        const string currentReply = "Current character";
        var updates = new List<CharacterInfoSystem.CharacterData>();
        void Capture(CharacterInfoSystem.CharacterData data)
        {
            if (data.Briefing is deletedReply or previousReply or currentReply)
                updates.Add(data);
        }

        var info = CEntMan.System<CharacterInfoSystem>();
        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.TryGetEntity(deleted, out _), Is.False);
            Assert.That(CEntMan.TryGetEntity(previous, out _), Is.True);
            info.OnCharacterUpdate += Capture;
        });

        try
        {
            await Server.WaitPost(() =>
            {
                var channel = ServerSession!.Channel;
                SEntMan.EntityNetManager.SendSystemNetworkMessage(new CharacterInfoEvent(deleted, new(), deletedReply, null), channel);
                SEntMan.EntityNetManager.SendSystemNetworkMessage(new CharacterInfoEvent(previous, new(), previousReply, null), channel);
                SEntMan.EntityNetManager.SendSystemNetworkMessage(new CharacterInfoEvent(Player, new(), currentReply, null), channel);
            });
            await RunTicks(15);
            await Client.WaitAssertion(() =>
            {
                Assert.That(updates.Select(data => data.Briefing), Is.EqualTo(new[] { currentReply }));
                Assert.That(updates[0].Entity, Is.EqualTo(ToClient(Player)));
            });
        }
        finally
        {
            await Client.WaitPost(() => info.OnCharacterUpdate -= Capture);
        }
    }
}
