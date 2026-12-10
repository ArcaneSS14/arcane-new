using System.Linq;
using Content.Client._Arcane.Emotes;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Chat;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Speech;
using Robust.Client.Console;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using ClientChatSystem = Content.Client.Chat.ChatSystem;
using ServerChatSystem = Content.Server.Chat.Systems.ChatSystem;

namespace Content.IntegrationTests.Tests._Arcane.Emotes;

public sealed class RpBinderNativeEmoteTest : InteractionTest
{
    private const string WhitelistedEmote = "RpBinderTestWhitelist";
    private const string BlacklistedEmote = "RpBinderTestBlacklist";
    private const string UnavailableEmote = "RpBinderTestUnavailable";
    private const string GrantedSpeaker = "RpBinderTestGrantedSpeaker";
    private const string OrdinarySpeaker = "RpBinderTestOrdinarySpeaker";

    protected override string PlayerPrototype => "MobHuman";

    [TestPrototypes]
    private const string Prototypes = """
- type: emote
  id: RpBinderTestWhitelist
  name: chat-emote-name-scream
  whitelist:
    components:
    - MobState
  chatTriggers: [rpbindertestwhitelist]

- type: emote
  id: RpBinderTestBlacklist
  name: chat-emote-name-scream
  blacklist:
    components:
    - Speech
  chatTriggers: [rpbindertestblacklist]

- type: emote
  id: RpBinderTestUnavailable
  name: chat-emote-name-scream
  available: false
  chatTriggers: [rpbindertestunavailable]

- type: entity
  id: RpBinderTestGrantedSpeaker
  parent: InteractionTestMob
  components:
  - type: Speech
    allowedEmotes: [RpBinderTestWhitelist, RpBinderTestBlacklist, RpBinderTestUnavailable]

- type: entity
  id: RpBinderTestOrdinarySpeaker
  parent: InteractionTestMob
  components:
  - type: Speech
""";

    [Test]
    public async Task NativeBinderUsesTheSamePermissionsAsServerChat()
    {
        var granted = await Spawn(GrantedSpeaker, PlayerCoords);
        var ordinary = await Spawn(OrdinarySpeaker, PlayerCoords);
        var noSpeech = await Spawn("InteractionTestMob", PlayerCoords);
        await RunUntilSynced();

        (NetEntity Entity, string Emote, bool Allowed)[] cases =
        [
            (granted, WhitelistedEmote, true),
            (ordinary, WhitelistedEmote, false),
            (granted, BlacklistedEmote, true),
            (ordinary, BlacklistedEmote, false),
            (granted, UnavailableEmote, true),
            (ordinary, UnavailableEmote, false),
            (noSpeech, UnavailableEmote, false),
        ];

        await Server.WaitAssertion(() =>
        {
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            var chat = SEntMan.System<ServerChatSystem>();
            Assert.That(SEntMan.HasComponent<SpeechComponent>(ToServer(noSpeech)), Is.False);
            foreach (var (entity, id, allowed) in cases)
                Assert.That(chat.AllowedToUseEmote(ToServer(entity), prototypes.Index<EmotePrototype>(id)),
                    Is.EqualTo(allowed), $"Unexpected server permission for {entity} and {id}.");
        });

        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var chat = CEntMan.System<ClientChatSystem>();
            Assert.That(CEntMan.HasComponent<SpeechComponent>(ToClient(noSpeech)), Is.False);
            foreach (var (entity, id, allowed) in cases)
            {
                var player = ToClient(entity);
                var emote = prototypes.Index<EmotePrototype>(id);
                Assert.That(chat.AllowedToUseEmote(player, emote), Is.EqualTo(allowed));
                Assert.That(RpBinderController.CanPlayNative(CEntMan, player, emote), Is.EqualTo(allowed),
                    $"Unexpected binder permission for {entity} and {id}.");
            }
        });
    }

    [Test]
    public async Task LocalBinderCommandPreservesPunctuationWithoutTransmittingOnHeadset()
    {
        const string speech = "... Will wait.";
        const string action = ";Checks the vitals.";
        await AddAtmosphere();
        await Server.WaitAssertion(() =>
        {
            var minds = SEntMan.System<SharedMindSystem>();
            var mind = minds.CreateMind(ServerSession!.UserId);
            minds.TransferTo(mind, SPlayer);
            var headset = SEntMan.SpawnAtPosition("ClothingHeadsetGrey", SEntMan.GetComponent<TransformComponent>(SPlayer).Coordinates);
            Assert.That(SEntMan.System<InventorySystem>().TryEquip(SPlayer, headset, "ears", silent: true, force: true), Is.True);
        });
        await RunUntilSynced();

        await Client.WaitPost(() =>
        {
            var console = Client.ResolveDependency<IClientConsoleHost>();
            console.ExecuteCommand($"arcane-rp-local say \"{speech}\"");
            console.ExecuteCommand($"arcane-rp-local me \"{action}\"");
        });
        await RunTicks(15);

        await Client.WaitAssertion(() =>
        {
            var chat = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>();
            var messages = chat.History.Select(entry => entry.Msg).Where(message => message.SenderEntity == Player).ToArray();
            Assert.That(messages.Where(message => message.Message.Contains("Will wait.")).Select(message => (message.Channel, message.Message)),
                Is.EqualTo(new[] { (ChatChannel.Local, speech) }));
            Assert.That(messages.Where(message => message.Message.Contains("Checks the vitals.")).Select(message => (message.Channel, message.Message)),
                Is.EqualTo(new[] { (ChatChannel.Emotes, action) }));
        });
    }
}
