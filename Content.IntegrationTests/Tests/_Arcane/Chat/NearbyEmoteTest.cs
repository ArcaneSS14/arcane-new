using System.Linq;
using System.Numerics;
using Content.Client.Chat.Managers;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server.Chat.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.Damage.ForceSay;
using Content.Shared.Eye;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.StatusEffectNew;
using Robust.Client.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane.Chat;

public sealed class NearbyEmoteTest : GameTest
{
    [Test]
    public async Task NearbyAudienceIsPhysicalAndQuietSpeechPreservesPermission()
    {
        var map = await Pair.CreateTestMap();
        var origin = map.GridCoords.Offset(new Vector2(0.5f, 0.5f));
        var boundary = origin.Offset(new Vector2(3f, 0f));
        var destination = origin.Offset(new Vector2(2f, 0f));
        EntityUid source = default;
        EntityUid listener = default;
        EntityUid wall = default;
        var chat = Server.System<ChatSystem>();
        var transforms = Server.System<SharedTransformSystem>();
        var blocker = Server.System<ActionBlockerSystem>();

        await Server.WaitAssertion(() =>
        {
            var maps = Server.System<SharedMapSystem>();
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            var plating = new Tile(tiles["Plating"].TileId);
            for (var x = 1; x <= 3; x++)
                maps.SetTile(map.Grid, new Vector2i(x, 0), plating);

            source = SSpawnAtPosition("MobHuman", origin);
            listener = SSpawnAtPosition("MobHuman", boundary);
            Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.True, "Three tiles are inclusive.");

            transforms.SetCoordinates(listener, boundary.Offset(new Vector2(0.005f, 0f)));
            Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.False, "A body just beyond three tiles is outside the audience.");
            transforms.SetCoordinates(listener, destination);

            var ghost = SSpawnAtPosition("MobObserver", destination);
            Assert.That(chat.CanReceiveNearbyEmote(source, ghost), Is.False);

            var visibility = Server.System<VisibilitySystem>();
            var layer = SEntMan.EnsureComponent<VisibilityComponent>(listener);
            var originalLayer = layer.Layer;
            visibility.SetLayer((listener, layer), (ushort) VisibilityFlags.Ghost);
            Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.False, "A body on a hidden layer is not a nearby recipient.");
            Assert.That(chat.CanReceiveNearbyEmote(listener, source), Is.False, "A hidden source must not disclose itself.");
            visibility.SetLayer((listener, layer), originalLayer);
            Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.True);

            var remoteMap = maps.CreateMap(out var remoteMapId);
            try
            {
                transforms.SetCoordinates(listener, new EntityCoordinates(remoteMap, destination.Position));
                Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.False);
            }
            finally
            {
                transforms.SetCoordinates(listener, destination);
                maps.DeleteMap(remoteMapId);
            }

            wall = SSpawnAtPosition("WallSolid", origin.Offset(Vector2.UnitX));
        });

        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.False, "A nearby body behind a wall cannot receive the message.");
            SDeleteNow(wall);
        });

        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.True, "Removing the obstruction restores eligibility.");

            var containers = Server.System<SharedContainerSystem>();
            var holder = SSpawnAtPosition(null, destination);
            var container = containers.EnsureContainer<Container>(holder, "nearby-emote");
            container.ShowContents = false;
            container.OccludesLight = true;
            Assert.That(containers.Insert(listener, container), Is.True);
            Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.False, "An opaque container must block the message across its boundary.");
            container.ShowContents = true;
            container.OccludesLight = false;
            Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.True, "A transparent container is not an obstruction.");
            Assert.That(containers.Remove(listener, container), Is.True);
            transforms.SetCoordinates(listener, destination);
            Assert.That(chat.CanReceiveNearbyEmote(source, listener), Is.True);
        });

        await AssertConnectedChatContracts(listener);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<SleepingSystem>().TrySleeping(source), Is.True);
            Assert.That(blocker.CanSpeak(source, quiet: true), Is.False);
            SEntMan.EnsureComponent<AllowNextCritSpeechComponent>(source).Timeout = TimeSpan.MaxValue;
            Assert.That(blocker.CanSpeak(source, quiet: true), Is.True);
        });

        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<AllowNextCritSpeechComponent>(source), Is.True,
                "Checking typing eligibility must not consume the one permitted speech attempt.");
            Assert.That(blocker.CanSpeak(source), Is.True);
        });

        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<AllowNextCritSpeechComponent>(source), Is.False);
            Assert.That(blocker.CanSpeak(source), Is.False);
        });
    }

    private async Task AssertSpeechTypingFollowsMute(EntityUid source)
    {
        var clientSource = ToClientUid(source);
        var appearance = Server.System<SharedAppearanceSystem>();
        var typing = Server.System<SharedTypingIndicatorSystem>();
        var status = Server.System<StatusEffectsSystem>();
        EntProtoId muted = "StatusEffectMuted";

        foreach (var state in new[] { TypingIndicatorState.Idle, TypingIndicatorState.Typing })
        {
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                new TypingChangedEvent(CEntMan.GetNetEntity(clientSource), state, ChatSelectChannel.Local, '\0', '\0')));
            await Pair.RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                AssertSpeechState(state);
                Assert.That(status.TryAddStatusEffect(source, muted, out _), Is.True);
                AssertSpeechState(TypingIndicatorState.None);
                Assert.That(status.TryRemoveStatusEffect(source, muted), Is.True);
            });

            // Removal queues deletion. No new typing request should be needed to restore the previous state.
            await Pair.RunTicksSync(1);
            await Server.WaitAssertion(() =>
            {
                Assert.That(status.HasStatusEffect(source, muted), Is.False);
                AssertSpeechState(state);
            });
        }

        await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
            new TypingChangedEvent(CEntMan.GetNetEntity(clientSource), TypingIndicatorState.None, ChatSelectChannel.None, '\0', '\0')));
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() => AssertSpeechState(TypingIndicatorState.None));

        void AssertSpeechState(TypingIndicatorState expected)
        {
            Assert.That(appearance.TryGetData<TypingIndicatorState>(source, TypingIndicatorVisuals.State, out var displayed), Is.True);
            Assert.That(displayed, Is.EqualTo(expected));
            Assert.That(typing.GetSpeechRelayState(source), Is.EqualTo(expected));
        }
    }

    private async Task AssertBodyEmoteIndicators(EntityUid source, EntityUid mind)
    {
        var appearance = Server.System<SharedAppearanceSystem>();
        var minds = Server.System<SharedMindSystem>();
        ProtoId<TypingIndicatorPolicyPrototype> policyId = "default";
        var commonVisual = string.Empty;
        var xenoVisual = string.Empty;

        await Server.WaitAssertion(() =>
        {
            commonVisual = SProtoMan.Index(policyId).Emote.Id;
            foreach (var (prototype, usesBodyVisual) in new[]
                     {
                         ("MobShadowkin", false),
                         ("MobShadowling", false),
                         ("MobHumanoidXeno", true)
                     })
            {
                var proto = SProtoMan.Index<EntityPrototype>(prototype);
                Assert.That(proto.TryComp<HumanoidProfileComponent>(out _, Server.EntMan.ComponentFactory), Is.True, prototype);
                Assert.That(proto.TryComp<TypingIndicatorComponent>(out var protoTyping, Server.EntMan.ComponentFactory), Is.True, prototype);
                Assert.That(protoTyping!.TypingIndicatorPrototype.Id, Is.Not.EqualTo(commonVisual), prototype);
                Assert.That(protoTyping.UseBodyForEmotes, Is.EqualTo(usesBodyVisual), prototype);
                if (usesBodyVisual)
                    xenoVisual = protoTyping.TypingIndicatorPrototype.Id;
            }
        });

        await AssertVisual(source, commonVisual);

        EntityUid probe = default;
        try
        {
            await Server.WaitAssertion(() =>
            {
                probe = SSpawnAtPosition("MobHumanoidXeno", SComp<TransformComponent>(source).Coordinates);
                minds.TransferTo(mind, probe, ghostCheckOverride: true, createGhost: false);
                Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(probe));
            });
            await Pair.RunUntilSynced();
            await AssertVisual(probe, xenoVisual);
        }
        finally
        {
            if (probe != default)
            {
                await Server.WaitPost(() =>
                {
                    minds.TransferTo(mind, source, ghostCheckOverride: true, createGhost: false);
                    SDeleteNow(probe);
                });
                await Pair.RunUntilSynced();
            }
        }

        async Task AssertVisual(EntityUid body, string expected)
        {
            var clientBody = ToClientUid(body);
            foreach (var channel in new[] { ChatSelectChannel.Emotes, ChatSelectChannel.NearbyEmotes })
            {
                await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                    new TypingChangedEvent(CEntMan.GetNetEntity(clientBody), TypingIndicatorState.Typing, channel, '\0', '\0')));
                await Pair.RunUntilSynced();
                await Server.WaitAssertion(() =>
                {
                    Assert.That(appearance.TryGetData<TypingIndicatorState>(body, TypingIndicatorVisuals.State, out var state), Is.True);
                    Assert.That(state, Is.EqualTo(TypingIndicatorState.Typing));
                    Assert.That(appearance.TryGetData<string>(body, TypingIndicatorVisuals.Indicator, out var indicator), Is.True);
                    Assert.That(indicator, Is.EqualTo(expected));
                });
            }
        }
    }

    private async Task AssertConnectedChatContracts(EntityUid source)
    {
        const string message = ";nearby-emote-protocol-probe";
        EntityUid? previousAttachment = null;
        EntityUid? previousBody = null;
        EntityUid? mindId = null;
        var createdMind = false;
        var session = ServerSession!;
        try
        {
            await Server.WaitAssertion(() =>
            {
                Assert.That(session.Status, Is.EqualTo(SessionStatus.InGame));
                previousAttachment = session.AttachedEntity;
                var minds = Server.System<SharedMindSystem>();
                createdMind = Pair.PlayerData?.Mind == null;
                var mind = minds.GetOrCreateMind(session.UserId);
                Assert.That(mind.Comp.VisitingEntity, Is.Null);
                mindId = mind.Owner;
                previousBody = mind.Comp.OwnedEntity;
                minds.TransferTo(mind.Owner, source, ghostCheckOverride: true, createGhost: false);
                Assert.That(session.AttachedEntity, Is.EqualTo(source));
            });
            await Pair.RunUntilSynced();

            await AssertSpeechTypingFollowsMute(source);

            var previousCount = 0;
            await Client.WaitPost(() =>
            {
                var history = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
                previousCount = history.Count(entry => entry.Msg.Message == message);
                Client.ResolveDependency<IChatManager>().SendMessage(message, ChatSelectChannel.NearbyEmotes);
            });
            await Pair.RunUntilSynced();
            await Client.WaitAssertion(() =>
            {
                var history = Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History;
                var received = history.Where(entry => entry.Msg.Message == message).ToArray();
                Assert.That(received, Has.Length.EqualTo(previousCount + 1));
                Assert.That(received[^1].Msg.Channel, Is.EqualTo(ChatChannel.Emotes));
                Assert.That(received[^1].Msg.SuppressReplay, Is.True);
            });

            await AssertBodyEmoteIndicators(source, mindId!.Value);
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                if (mindId is { } mind)
                {
                    var minds = Server.System<SharedMindSystem>();
                    if (createdMind)
                    {
                        minds.WipeMind(mind);
                        // The detached body retains LastMind until it is deleted.
                        SDeleteNow(source);
                        SDeleteNow(mind);
                    }
                    else
                    {
                        minds.TransferTo(mind, previousBody, ghostCheckOverride: true, createGhost: false);
                    }
                }
                Server.PlayerMan.SetAttachedEntity(session, previousAttachment);
            });
        }
    }
}
