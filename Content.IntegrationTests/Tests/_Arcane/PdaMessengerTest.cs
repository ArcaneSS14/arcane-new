#nullable enable
using System;
using System.Linq;
using Content.Arcane.Client.PdaMessenger;
using Content.Arcane.Server.NanoGallery;
using Content.Arcane.Server.PdaMessenger;
using Content.Arcane.Shared.NanoGallery;
using Content.Arcane.Shared.PdaMessenger;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Power.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.CartridgeLoader;
using Content.Shared.Chat;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.GameTicking;
using Content.Shared.PDA;
using Content.Shared.PDA.Ringer;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class PdaMessengerTest : InteractionTest
{
    private EntityUid _relay;
    private EntityUid _station;

    private async Task SetupRelay(string prototype = "PdaMessengerServer")
    {
        await Server.WaitAssertion(() =>
        {
            var stations = SEntMan.System<ServerStationSystem>();
            var center = SEntMan.GetCoordinates(TargetCoords);
            _station = SEntMan.SpawnAttachedTo("TestStation", center);
            stations.AddGridToStation(_station, MapData.Grid);
            _relay = SEntMan.SpawnAttachedTo(prototype, center);
            SEntMan.System<PowerReceiverSystem>().SetNeedsPower(_relay, false);
        });
    }

    [Test]
    public async Task PortraitUsesTheJobUniformWithoutSavedChoicesOrEquippedItems()
    {
        await Client.WaitAssertion(() =>
        {
            var prototypes = Client.ResolveDependency<IPrototypeManager>();
            var profile = HumanoidCharacterProfile.DefaultWithSpecies("Human");
            ProtoId<JobPrototype> captain = "Captain";
            ProtoId<JobPrototype> passenger = "Passenger";
            Assert.That(PdaMessengerPortraitControl.StockJumpsuit(prototypes, prototypes.Index(captain), profile),
                Is.EqualTo("ClothingUniformJumpsuitCaptain"));
            Assert.That(PdaMessengerPortraitControl.StockJumpsuit(prototypes, prototypes.Index(passenger), profile),
                Is.EqualTo("ClothingUniformJumpsuitColorGrey"));
        });
    }

    [Test]
    public async Task IssuedIdGetsOnePrivateChatLineAndReplyOpensOnlyItsThread()
    {
        await SetupRelay("TelecomServerFilledCommon");
        var sender = await SpawnMessengerPda();
        var recipient = await SpawnMessengerPda(held: true);
        string recipientId = null!;
        string id = null!;
        await Server.WaitAssertion(() =>
        {
            SEntMan.EventBus.RaiseEvent(EventSource.Local, new PlayerSpawnCompleteEvent(
                SPlayer, ServerSession!, "Passenger", false, true, 1, _station,
                HumanoidCharacterProfile.DefaultWithSpecies("Human")));
            var card = Card(recipient);
            Assert.That(card.ChatOwner, Is.EqualTo(ServerSession!.UserId));
            Assert.That(card.Portrait?.Job.Id, Is.EqualTo("Passenger"));
            recipientId = card.UserId!;
            id = PdaMessengerConversation.GetId(Card(sender).UserId!, recipientId);
        });
        await RunTicks(30);
        await OpenMessenger(sender);
        var text = "PDA " + Guid.NewGuid().ToString("N");
        await Send(sender, new PdaMessengerSendMessage(recipientId, text));
        await Pair.RunUntilSynced();

        Guid token = default;
        await Client.WaitAssertion(() =>
        {
            var history = UiMan.GetUIController<ChatUIController>().History;
            var line = history.Single(item => item.Msg.Message == text).Msg;
            Assert.That(line.Channel, Is.EqualTo(ChatChannel.Server));
            Assert.That(line.WrappedMessage, Does.Contain(text));
            Assert.That(line.WrappedMessage, Does.Contain(Loc.GetString("pda-messenger-chat-reply")));
            const string prefix = "command=\"nanomax-reply ";
            var start = line.WrappedMessage.IndexOf(prefix, StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThanOrEqualTo(0));
            token = Guid.ParseExact(line.WrappedMessage.Substring(start + prefix.Length, 32), "N");
        });

        await Client.WaitPost(() => Client.ResolveDependency<IClientConsoleHost>()
            .RemoteExecuteCommand(null, $"nanomax-reply {token:N}"));
        await RunTicks(15);
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SUiSys.IsUiOpen(ToServer(recipient), PdaUiKey.Key, SPlayer), Is.True);
            Assert.That(Cartridge(recipient).OpenConversation, Is.EqualTo(id));
            Assert.That(Relay.Conversations[id].Messages, Has.Count.EqualTo(1));
            Assert.That(Relay.Conversations[id].Messages.Single().IsRead, Is.True);
        });

        await Send(recipient, new PdaMessengerSetPresence(PdaMessengerPresence.DoNotDisturb));
        await CloseBui(PdaUiKey.Key, recipient);
        await OpenMessenger(sender);
        await WaitToPost();
        // Wait for the first, audible message's ringtone so an already active ringer cannot mask a restart.
        var ringing = true;
        for (var i = 0; i < 10 && ringing; i++)
        {
            await RunTicks((int) Math.Ceiling(1 / Server.Timing.TickPeriod.TotalSeconds));
            await Server.WaitAssertion(() => ringing = SEntMan.GetComponent<RingerComponent>(ToServer(recipient)).Active);
        }
        Assert.That(ringing, Is.False, "The original ringtone must have stopped before exercising Do Not Disturb.");
        await Send(sender, new PdaMessengerSendMessage(recipientId, text + " silent"));
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var history = UiMan.GetUIController<ChatUIController>().History;
            Assert.That(history.Any(item => item.Msg.Message == text + " silent"), Is.False);
        });

        await Server.WaitAssertion(() =>
        {
            Assert.That(Card(recipient).History[id].Messages, Has.Count.EqualTo(2));
            Assert.That(SEntMan.GetComponent<RingerComponent>(ToServer(recipient)).Active, Is.False,
                "Do Not Disturb must deliver the message without starting the PDA ringtone or vibration.");
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(ToServer(recipient),
                PdaComponent.PdaIdSlotId, null, out _, doAfter: false), Is.True);
            var system = SEntMan.System<PdaMessengerCartridgeSystem>();
            Assert.That(system.TryOpenChatReply(ServerSession!, token), Is.False);
            Assert.That(SUiSys.IsUiOpen(ToServer(recipient), PdaUiKey.Key, SPlayer), Is.False);
        });
    }

    [Test]
    public async Task PrivateGroupAndSettingsFollowTheIssuedIdBetweenPdas()
    {
        await SetupRelay();
        var creator = await SpawnMessengerPda();
        var recipient = await SpawnMessengerPda();
        var outsider = await SpawnMessengerPda();
        await RunTicks(30);

        string creatorId = null!;
        string recipientId = null!;
        string outsiderId = null!;
        await Server.WaitAssertion(() =>
        {
            creatorId = Card(creator).UserId!;
            recipientId = Card(recipient).UserId!;
            outsiderId = Card(outsider).UserId!;
            Assert.That(Relay.Directory.Keys, Is.SupersetOf(new[] { creatorId, recipientId, outsiderId }));
        });

        await OpenMessenger(creator);
        await Send(creator, new PdaMessengerCreateGroup("Shift notes", new() { recipientId }));
        string groupId = null!;
        await Server.WaitAssertion(() =>
        {
            var group = Relay.Conversations.Values.Single(thread => thread.Title == "Shift notes");
            groupId = group.Id;
            Assert.That(group.Participants.Select(contact => contact.UserId), Is.EquivalentTo(new[] { creatorId, recipientId }));
        });
        Guid image = default;
        await Server.WaitAssertion(() =>
        {
            // The original is available only in the creator's gallery, not to other callers of the cartridge.
            var media = SEntMan.System<PdaMediaStoreSystem>();
            var entry = media.Store("Cargo", PdaMediaSourceKind.Photo, new PdaMediaImage(96, 96, null, new byte[96 * 96 * 3]));
            image = entry!.ImageId;
            Assert.That(SEntMan.System<NanoGallerySystem>().SaveFromChat(SEntMan.GetEntity(creator), SPlayer, image), Is.True);
        });
        await WaitToPost();
        await Send(creator, new PdaMessengerSendMessage(groupId, "Check the cargo manifest.", image));

        await Server.WaitAssertion(() =>
        {
            var history = Cartridge(recipient).History[recipientId][groupId];
            Assert.That(history.Messages.Single().Text, Is.EqualTo("Check the cargo manifest."));
            Assert.That(Cartridge(outsider).History[outsiderId].Keys, Does.Not.Contain(groupId));
        });

        await OpenMessenger(recipient);
        var post = -1;
        await Server.WaitAssertion(() =>
        {
            var delivered = Card(recipient).History[groupId].Messages.Single();
            Assert.That(delivered.ImageId, Is.EqualTo(image));
            post = delivered.Id;
        });
        await Send(recipient, new PdaMessengerCommand(PdaMessengerAction.SaveImage, groupId, post));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<NanoGallerySystem>().Contains(SEntMan.GetEntity(recipient), image), Is.True);
        });
        await Send(recipient, new PdaMessengerSetPresence(PdaMessengerPresence.DoNotDisturb));
        await Send(recipient, new PdaMessengerSendMessage(outsiderId, "Private note."));
        await Send(recipient, new PdaMessengerCommand(PdaMessengerAction.Mute, groupId));
        await Send(recipient, new PdaMessengerSetBlocked(creatorId, true));
        await Server.WaitAssertion(() => AssertPreferences(Card(recipient)));

        // A registered non-member can't post to the group by supplying its actual ID.
        await OpenMessenger(outsider);
        await Send(outsider, new PdaMessengerSendMessage(groupId, "Not a member."));
        await WaitToPost();
        await Send(outsider, new PdaMessengerSendMessage(creatorId, "Unowned image.", image));
        await Send(outsider, new PdaMessengerCommand(PdaMessengerAction.SaveImage, groupId, post));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Relay.Conversations.Keys, Does.Not.Contain(PdaMessengerConversation.GetId(creatorId, outsiderId)));
            Assert.That(SEntMan.System<NanoGallerySystem>().Contains(SEntMan.GetEntity(outsider), image), Is.False);
        });
        await OpenMessenger(creator);
        await Send(creator, new PdaMessengerSendMessage(recipientId, "Blocked DM."));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Relay.Conversations[groupId].Messages, Has.Count.EqualTo(1));
            Assert.That(Relay.Conversations.Keys, Does.Not.Contain(PdaMessengerConversation.GetId(creatorId, recipientId)));
        });

        // DND and group mute silence alerts but do not stop message delivery or unread accounting.
        await CloseBui(PdaUiKey.Key, recipient);
        await RunTicks((int) System.Math.Ceiling(3 / Server.Timing.TickPeriod.TotalSeconds));
        await Send(creator, new PdaMessengerSendMessage(groupId, "A notice while muted."));
        await Server.WaitAssertion(() =>
        {
            var device = Cartridge(recipient);
            Assert.That(device.History[recipientId][groupId].Messages.Select(message => message.Text),
                Is.EqualTo(new[] { "Check the cargo manifest.", "A notice while muted." }));
            Assert.That(device.Unread[groupId], Is.GreaterThan(0));
        });

        var replacement = await SpawnMessengerPda();
        await Server.WaitAssertion(() =>
        {
            var slots = SEntMan.System<ItemSlotsSystem>();
            var source = SEntMan.GetEntity(recipient);
            var target = SEntMan.GetEntity(replacement);
            Assert.That(slots.TryEject(source, PdaComponent.PdaIdSlotId, null, out var original, doAfter: false), Is.True);
            Assert.That(slots.TryEject(target, PdaComponent.PdaIdSlotId, null, out _, doAfter: false), Is.True);
            Assert.That(slots.TryInsert(target, PdaComponent.PdaIdSlotId, original!.Value, null), Is.True);
        });

        await OpenMessenger(replacement);
        await Server.WaitAssertion(() =>
        {
            var card = Card(replacement);
            Assert.That(card.UserId, Is.EqualTo(recipientId));
            AssertPreferences(card);
            var direct = PdaMessengerConversation.GetId(recipientId, outsiderId);
            Assert.That(card.History[direct].Messages.Single().Text, Is.EqualTo("Private note."));
            Assert.That(Cartridge(replacement).History[recipientId][groupId].Messages.Select(message => message.Text),
                Is.EqualTo(new[] { "Check the cargo manifest.", "A notice while muted." }));
        });

        void AssertPreferences(PdaMessengerIdComponent card)
        {
            Assert.That(card.Presence, Is.EqualTo(PdaMessengerPresence.DoNotDisturb));
            Assert.That(card.MutedConversationIds, Does.Contain(groupId));
            Assert.That(card.BlockedUserIds, Does.Contain(creatorId));
        }
    }

    [TestCase("PassengerPDA", "NanoChatCartridge")]
    [TestCase("NavyCaptainPDA", "PdaMessengerCartridge")]
    [TestCase("HighCommandPDA", "PdaMessengerCartridge")]
    [TestCase("SyndiOperativePDA", "NanoChatCartridge")]
    public async Task ShippedPdasHaveOneNanoMaxAndRejectDuplicateCartridges(string prototype, string cartridge)
    {
        var pda = await Spawn(prototype);
        var alias = await Spawn("PdaMessengerCartridge");
        await RunTicks(5);
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.GetEntity(pda);
            var loader = SEntMan.GetComponent<CartridgeLoaderComponent>(uid);
            var system = SEntMan.System<CartridgeLoaderSystem>();
            var nanoMax = system.GetAllPrograms(uid)
                .Single(program => SEntMan.HasComponent<PdaMessengerCartridgeComponent>(program));
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(nanoMax).EntityPrototype!.ID, Is.EqualTo(cartridge));
            Assert.That(system.InstallProgram((uid, loader), "PdaMessengerCartridge"), Is.False);
            Assert.That(system.InstallProgram((uid, loader), "NanoChatCartridge"), Is.False);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(uid, CartridgeLoaderComponent.CartridgeSlotId,
                SEntMan.GetEntity(alias), SPlayer), Is.False);
        });
    }

    [Test]
    public async Task OnlyGroupCreatorSetsOwnedIconAndOnlyMembersCanFetchIt()
    {
        await SetupRelay();
        var creator = await SpawnMessengerPda();
        var member = await SpawnMessengerPda();
        var outsider = await SpawnMessengerPda();
        await RunTicks(30);

        string memberId = null!, outsiderId = null!, address = null!;
        Guid image = default, unowned = default;
        await Server.WaitAssertion(() =>
        {
            memberId = Card(member).UserId!;
            outsiderId = Card(outsider).UserId!;
            address = SEntMan.GetComponent<Content.Shared.DeviceNetwork.Components.DeviceNetworkComponent>(_relay).Address;
            var media = SEntMan.System<PdaMediaStoreSystem>();
            var pixels = new PdaMediaImage(1, 1, null, new byte[3]);
            image = media.Store("Icon", PdaMediaSourceKind.Photo, pixels)!.ImageId;
            unowned = media.Store("Other icon", PdaMediaSourceKind.Photo, pixels)!.ImageId;
            Assert.That(SEntMan.System<NanoGallerySystem>().SaveFromChat(ToServer(creator), SPlayer, image), Is.True);
        });

        await OpenMessenger(creator);
        await Send(creator, new PdaMessengerCreateGroup("Badge", new() { memberId }));
        string groupId = null!;
        await Server.WaitAssertion(() => groupId = Relay.Conversations.Values.Single(group => group.Title == "Badge").Id);

        await WaitToPost();
        await Send(creator, new PdaMessengerSetGroupIcon(groupId, unowned));
        await Server.WaitAssertion(() => Assert.That(Relay.Conversations[groupId].GroupIconId, Is.Null));
        await Send(creator, new PdaMessengerSetGroupIcon(groupId, image));
        await Server.WaitAssertion(() =>
        {
            var service = SEntMan.System<PdaMessengerServerSystem>();
            Assert.That(Relay.Conversations[groupId].GroupIconId, Is.EqualTo(image));
            Assert.That(Card(member).History[groupId].GroupIconId, Is.EqualTo(image));
            Assert.That(service.CanFetchGroupIcon(address, ToServer(member), memberId, image), Is.True);
            Assert.That(service.CanFetchGroupIcon(address, ToServer(outsider), outsiderId, image), Is.False);
            var uid = ToServer(creator);
            var programs = SEntMan.System<CartridgeLoaderSystem>();
            var gallery = programs.TryGetProgram<NanoGalleryCartridgeComponent>(uid)!.Value.Owner;
            programs.ActivateProgram((uid, SEntMan.GetComponent<CartridgeLoaderComponent>(uid)), gallery);
        });
        await Pair.RunUntilSynced();
        await SendBui(PdaUiKey.Key, new CartridgeUiMessage(new NanoGalleryEditMessage(image, null)), creator);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.System<NanoGallerySystem>().Contains(ToServer(creator), image), Is.False);
            Assert.That(SEntMan.System<PdaMessengerServerSystem>()
                .CanFetchGroupIcon(address, ToServer(member), memberId, image), Is.True);
        });

        await OpenMessenger(member);
        await Send(member, new PdaMessengerSetGroupIcon(groupId, null));
        await Server.WaitAssertion(() => Assert.That(Relay.Conversations[groupId].GroupIconId, Is.EqualTo(image)));

        await OpenMessenger(creator);
        await WaitToPost();
        await Send(creator, new PdaMessengerSetGroupIcon(groupId, null));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Relay.Conversations[groupId].GroupIconId, Is.Null);
            Assert.That(Card(member).History[groupId].GroupIconId, Is.Null);
            Assert.That(SEntMan.System<PdaMessengerServerSystem>()
                .CanFetchGroupIcon(address, ToServer(member), memberId, image), Is.False);
        });
    }

    private PdaMessengerServerComponent Relay => SEntMan.GetComponent<PdaMessengerServerComponent>(_relay);

    private PdaMessengerIdComponent Card(NetEntity pda)
    {
        var card = SEntMan.GetComponent<PdaComponent>(SEntMan.GetEntity(pda)).ContainedId;
        return SEntMan.GetComponent<PdaMessengerIdComponent>(card!.Value);
    }

    private PdaMessengerCartridgeComponent Cartridge(NetEntity pda)
        => SEntMan.System<CartridgeLoaderSystem>()
            .TryGetProgram<PdaMessengerCartridgeComponent>(SEntMan.GetEntity(pda))!.Value.Comp;

    private async Task<NetEntity> SpawnMessengerPda(bool held = false)
    {
        return held ? await PlaceInHands("PassengerPDA") : await Spawn("PassengerPDA");
    }

    private async Task OpenMessenger(NetEntity pda)
    {
        await Server.WaitAssertion(() =>
        {
            var uid = SEntMan.GetEntity(pda);
            var loader = SEntMan.GetComponent<CartridgeLoaderComponent>(uid);
            var programs = SEntMan.System<CartridgeLoaderSystem>();
            var messenger = programs.TryGetProgram<PdaMessengerCartridgeComponent>(uid)!.Value.Owner;
            var ui = SEntMan.System<SharedUserInterfaceSystem>();
            if (!ui.IsUiOpen(uid, PdaUiKey.Key, SPlayer))
                Assert.That(ui.TryOpenUi(uid, PdaUiKey.Key, SPlayer), Is.True);
            if (loader.ActiveProgram != messenger)
                programs.ActivateProgram((uid, loader), messenger);
        });
        await RunTicks(5);
        await Pair.RunUntilSynced();
    }

    private async Task WaitToPost()
    {
        await RunTicks((int) Math.Ceiling(0.3 / Server.Timing.TickPeriod.TotalSeconds));
    }

    private async Task Send(NetEntity pda, IPdaMessengerUiMessagePayload action)
    {
        await SendBui(PdaUiKey.Key, new CartridgeUiMessage(new PdaMessengerUiMessageEvent(action)), pda);
        await RunTicks(10);
    }
}
