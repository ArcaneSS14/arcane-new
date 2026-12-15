using System.Linq;
using System.Numerics;
using Content.Arcane.Shared.TapeRecorder;
using Content.Goobstation.Client.TapeRecorder.UI;
using Content.Goobstation.Shared.TapeRecorder;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Arcane.TapeRecorder;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Guidebook;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Arcane;

public sealed class DetectiveTapeTest : InteractionTest
{
    [Test]
    public async Task DetectiveDevicesExposePairingHelpInExamineAndReceiverWindow()
    {
        var receiver = await PlaceInHands("ArcaneDetectiveReceiver");
        var bug = await Spawn("ArcaneDetectiveBug");
        await Client.WaitAssertion(() =>
        {
            var verbs = CEntMan.System<SharedVerbSystem>();
            foreach (var target in new[] { bug, receiver })
            {
                var examine = verbs.GetLocalVerbs(ToClient(target), CPlayer, typeof(ExamineVerb));
                Assert.That(examine.Select(verb => verb.Text), Does.Contain(Loc.GetString("guide-help-verb")));
            }
        });

        await Server.WaitAssertion(() =>
            Assert.That(SUiSys.TryOpenUi(ToServer(receiver), TapeRecorderUIKey.Key, SPlayer), Is.True));
        await Pair.RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            ProtoId<GuideEntryPrototype> guide = "ArcaneDetectiveBugGuide";
            Assert.That(GetWindow<TapeRecorderWindow>().HelpGuidebookIds, Is.EqualTo(new[] { guide }));
        });
    }

    [Test]
    public async Task FilledRecorderAndUnpairedReceiverObserveDifferentSources()
    {
        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var voice = SEntMan.SpawnAtPosition("MobHuman", coords);
            var local = SEntMan.SpawnAtPosition("TapeRecorderFilled", coords);
            var receiver = SEntMan.SpawnAtPosition("ArcaneDetectiveReceiver", coords);
            var containers = SEntMan.System<SharedContainerSystem>();
            TapeCassetteComponent Tape(EntityUid uid)
            {
                var slot = containers.GetContainer(uid, "cassette_tape");
                return SEntMan.GetComponent<TapeCassetteComponent>(slot.ContainedEntities[0]);
            }

            var listeners = SEntMan.System<ListeningSystem>();
            listeners.PingListeners(voice, "stopped", false, "TauCetiBasic");
            Assert.That(Tape(local).Buffer, Is.Empty);

            var startLocal = new ChangeModeTapeRecorderMessage(TapeRecorderMode.Recording);
            var startReceiver = new ChangeModeTapeRecorderMessage(TapeRecorderMode.Recording);
            SEntMan.EventBus.RaiseLocalEvent(local, startLocal);
            SEntMan.EventBus.RaiseLocalEvent(receiver, startReceiver);
            listeners.PingListeners(voice, "public local speech", false, "TauCetiBasic");

            listeners.PingListeners(voice, "private radio content", true, "TauCetiBasic", isRadioTransmission: true);
            var sound = new AudibleTapeEvent(voice, 4f, "arcane-tape-gunshot");
            SEntMan.EventBus.RaiseLocalEvent(voice, ref sound, true);
            Assert.That(Tape(local).Buffer.Count, Is.EqualTo(2));
            Assert.That(Tape(local).Buffer[0].Message, Is.EqualTo("public local speech"));
            Assert.That(Tape(local).Buffer[1].AudibleCue, Is.True);
            Assert.That(Tape(receiver).Buffer, Is.Empty);

            for (var i = 0; i < 270; i++)
                listeners.PingListeners(voice, "bounded", false, "TauCetiBasic");
            Assert.That(Tape(local).Buffer, Is.Empty);
            Assert.That(Tape(local).RecordedData.Count, Is.EqualTo(256));
            Assert.That(SEntMan.GetComponent<TapeRecorderComponent>(local).Mode, Is.EqualTo(TapeRecorderMode.Stopped));
        });
    }

    [Test]
    public async Task FullCassetteCanOverwriteImmediatelyAfterRewind()
    {
        var recorder = ToServer(await PlaceInHands("TapeRecorderFilled"));
        EntityUid voice = default;
        await Server.WaitAssertion(() =>
        {
            voice = SEntMan.SpawnAtPosition("MobHuman", SEntMan.GetCoordinates(PlayerCoords));
            var listeners = SEntMan.System<ListeningSystem>();
            SEntMan.EventBus.RaiseLocalEvent(recorder, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Recording));
            for (var i = 0; i <= 256; i++)
                listeners.PingListeners(voice, "old entry", false, "TauCetiBasic");

            var comp = SEntMan.GetComponent<TapeRecorderComponent>(recorder);
            Assert.That(comp.Mode, Is.EqualTo(TapeRecorderMode.Stopped));
            SEntMan.EventBus.RaiseLocalEvent(recorder, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Rewinding));
        });

        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var slot = SEntMan.System<SharedContainerSystem>().GetContainer(recorder, "cassette_tape");
            var tape = SEntMan.GetComponent<TapeCassetteComponent>(slot.ContainedEntities[0]);
            Assert.That(tape.CurrentPosition, Is.Zero);
            Assert.That(tape.RecordedData, Has.Count.EqualTo(256));
            SEntMan.EventBus.RaiseLocalEvent(recorder, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Recording));
            SEntMan.System<ListeningSystem>().PingListeners(voice, "replacement", false, "TauCetiBasic");
            Assert.That(tape.Buffer, Has.Count.EqualTo(1));
            SEntMan.EventBus.RaiseLocalEvent(recorder, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Stopped));
            Assert.That(tape.Buffer, Is.Empty);
            Assert.That(tape.RecordedData, Has.Count.EqualTo(1));
            Assert.That(tape.RecordedData[0].Message, Is.EqualTo("replacement"));
        });
    }

    [Test]
    public async Task NearbyHeldRecorderIgnoresDistantAndOffMapSounds()
    {
        var recorder = ToServer(await PlaceInHands("TapeRecorderFilled"));
        await Server.WaitAssertion(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(recorder, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Recording));
            var slot = SEntMan.System<SharedContainerSystem>().GetContainer(recorder, "cassette_tape");
            var tape = SEntMan.GetComponent<TapeCassetteComponent>(slot.ContainedEntities[0]);
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var far = SEntMan.SpawnAtPosition("Wrench", coords.Offset(new Vector2(6f, 0f)));
            var otherMap = MapSystem.CreateMap(out var otherId);
            var other = SEntMan.SpawnAtPosition("Wrench", new EntityCoordinates(otherMap, coords.Position));
            var near = SEntMan.SpawnAtPosition("Wrench", coords);
            foreach (var source in new[] { far, other, near })
            {
                var cue = new AudibleTapeEvent(source, 3f, "arcane-tape-audible-emote");
                SEntMan.EventBus.RaiseLocalEvent(source, ref cue, true);
                Assert.That(tape.Buffer.Count, Is.EqualTo(source == near ? 1 : 0));
            }

            MapSystem.DeleteMap(otherId);
            SEntMan.EventBus.RaiseLocalEvent(recorder, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Stopped));
            Assert.That(tape.Buffer, Is.Empty);
            Assert.That(tape.RecordedData, Has.Count.EqualTo(1));
            Assert.That(tape.RecordedData[0].AudibleCue, Is.True);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(recorder, "cassette_tape", null, out _), Is.True);
        });
    }

    [Test]
    public async Task PairedBugRelaysOnlyWhenEnabledAndWithinSignalRange()
    {
        var receiver = ToServer(await PlaceInHands("ArcaneDetectiveReceiver"));
        var bug = ToServer(await SpawnTarget("ArcaneDetectiveBug"));
        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var position = SEntMan.GetComponent<TransformComponent>(bug).Coordinates;
            var voice = SEntMan.SpawnAtPosition("MobHuman", position);
            var stranger = SEntMan.SpawnAtPosition("ArcaneDetectiveReceiver", coords);
            var mode = new ChangeModeTapeRecorderMessage(TapeRecorderMode.Recording);
            var otherMode = new ChangeModeTapeRecorderMessage(TapeRecorderMode.Recording);
            SEntMan.EventBus.RaiseLocalEvent(receiver, mode);
            SEntMan.EventBus.RaiseLocalEvent(stranger, otherMode);

            var containers = SEntMan.System<SharedContainerSystem>();
            TapeCassetteComponent Tape(EntityUid uid) => SEntMan.GetComponent<TapeCassetteComponent>(
                containers.GetContainer(uid, "cassette_tape").ContainedEntities[0]);

            var listeners = SEntMan.System<ListeningSystem>();
            listeners.PingListeners(voice, "disabled", false, "TauCetiBasic");
            Assert.That(Tape(receiver).Buffer, Is.Empty);

            SEntMan.GetComponent<DetectiveBugComponent>(bug).Enabled = true;
            var deniedPair = new InteractUsingEvent(SPlayer, receiver, bug, position);
            SEntMan.EventBus.RaiseLocalEvent(bug, deniedPair);
            listeners.PingListeners(voice, "unauthorized", false, "TauCetiBasic");
            Assert.That(Tape(receiver).Buffer, Is.Empty);

            HandSys.AddHand((SPlayer, Hands), "hand_left", HandLocation.Left);
            var id = SEntMan.SpawnAtPosition("DetectiveIDCard", coords);
            Assert.That(HandSys.TryPickupAnyHand(SPlayer, id), Is.True);
            Assert.That(SEntMan.System<AccessReaderSystem>().FindAccessTags(SPlayer),
                Does.Contain(new ProtoId<AccessLevelPrototype>("Security")));

            var pair = new InteractUsingEvent(SPlayer, receiver, bug, position);
            SEntMan.EventBus.RaiseLocalEvent(bug, pair);
            Assert.That(pair.Handled, Is.True);

            listeners.PingListeners(voice, "paired", false, "TauCetiBasic");
            Assert.That(Tape(receiver).Buffer.Count, Is.EqualTo(1));
            Assert.That(Tape(stranger).Buffer, Is.Empty);

            SEntMan.GetComponent<DetectiveBugComponent>(bug).Enabled = false;
            listeners.PingListeners(voice, "disabled while paired", false, "TauCetiBasic");
            Assert.That(Tape(receiver).Buffer.Count, Is.EqualTo(1));
            SEntMan.GetComponent<DetectiveBugComponent>(bug).Enabled = true;

            var transforms = SEntMan.System<SharedTransformSystem>();
            transforms.SetCoordinates(bug, position.Offset(new Vector2(22, 0)));
            transforms.SetCoordinates(voice, SEntMan.GetComponent<TransformComponent>(bug).Coordinates);
            listeners.PingListeners(voice, "out of range", false, "TauCetiBasic");
            Assert.That(Tape(receiver).Buffer.Count, Is.EqualTo(1));
            var shot = new AudibleTapeEvent(voice, 4f, "arcane-tape-gunshot");
            SEntMan.EventBus.RaiseLocalEvent(voice, ref shot, true);
            Assert.That(Tape(receiver).Buffer.Count, Is.EqualTo(1));
            transforms.SetCoordinates(bug, position);
            transforms.SetCoordinates(voice, position);
            SEntMan.EventBus.RaiseLocalEvent(voice, ref shot, true);
            Assert.That(Tape(receiver).Buffer.Count, Is.EqualTo(2));
            Assert.That(Tape(receiver).Buffer[1].AudibleCue, Is.True);
            Assert.That(Tape(stranger).Buffer, Is.Empty);

            var slots = SEntMan.System<ItemSlotsSystem>();
            foreach (var recorder in new[] { receiver, stranger })
            {
                SEntMan.EventBus.RaiseLocalEvent(recorder, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Stopped));
                Assert.That(slots.TryEject(recorder, "cassette_tape", null, out _), Is.True);
            }

            HandSys.DropAll((SPlayer, Hands));
        });

        await Pair.RunUntilSynced();
    }

    [Test]
    public async Task WallOccludesTapeRecordingWithinVoiceRange()
    {
        EntityUid wall = default;
        EntityUid voice = default;
        EntityUid local = default;
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            var barrier = SEntMan.GetCoordinates(TargetCoords);
            local = SEntMan.SpawnAtPosition("TapeRecorderFilled", coords);
            voice = SEntMan.SpawnAtPosition("MobHuman", barrier.Offset(new Vector2(1f, 0f)));
            wall = SEntMan.SpawnAtPosition("WallSolid", barrier);
            SEntMan.EventBus.RaiseLocalEvent(local, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Recording));
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var listeners = SEntMan.System<ListeningSystem>();
            var slot = SEntMan.System<SharedContainerSystem>().GetContainer(local, "cassette_tape");
            var tape = SEntMan.GetComponent<TapeCassetteComponent>(slot.ContainedEntities[0]);
            listeners.PingListeners(voice, "behind a wall", false, "TauCetiBasic");
            var cue = new AudibleTapeEvent(voice, 4f, "arcane-tape-audible-emote");
            SEntMan.EventBus.RaiseLocalEvent(voice, ref cue, true);
            Assert.That(tape.Buffer, Is.Empty);
            SEntMan.DeleteEntity(wall);
        });

        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var listeners = SEntMan.System<ListeningSystem>();
            var slot = SEntMan.System<SharedContainerSystem>().GetContainer(local, "cassette_tape");
            var tape = SEntMan.GetComponent<TapeCassetteComponent>(slot.ContainedEntities[0]);
            listeners.PingListeners(voice, "no wall", false, "TauCetiBasic");
            Assert.That(tape.Buffer.Count, Is.EqualTo(1));
            SEntMan.EventBus.RaiseLocalEvent(local, new ChangeModeTapeRecorderMessage(TapeRecorderMode.Stopped));
            Assert.That(tape.Buffer, Is.Empty);
            Assert.That(tape.RecordedData.Count, Is.EqualTo(1));
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryEject(local, "cassette_tape", null, out _), Is.True);
        });

        await Pair.RunUntilSynced();
    }
}
