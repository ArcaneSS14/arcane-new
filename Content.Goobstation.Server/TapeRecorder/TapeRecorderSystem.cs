// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Chat.Systems;
using Content.Server.Hands.Systems;
using Content.Shared.Chat;
using Content.Shared.Paper;
using Content.Shared.Speech;
using Content.Shared.Speech.Components;
using Content.Goobstation.Shared.TapeRecorder;
using System.Text;
// Arcane-Start
using Content.Shared._Arcane.TapeRecorder;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Physics;
// Arcane-End

namespace Content.Goobstation.Server.TapeRecorder;

public sealed partial class TapeRecorderSystem : SharedTapeRecorderSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private HandsSystem _hands = default!;
    [Dependency] private PaperSystem _paper = default!;

    // Arcane-Start
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<EntityUid> _nearby = [];
    private const int MaxTapeEntries = 256;
    // Arcane-End

    private StringBuilder _text = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AudibleTapeEvent>(OnAudibleSound); // Arcane

        Subs.BuiEvents<TapeRecorderComponent>(TapeRecorderUIKey.Key, subs =>
        {
            subs.Event<PrintTapeRecorderMessage>(OnPrintMessage);
        });
    }

    /// <summary>
    /// Given a time range, play all messages on a tape within said range, [start, end)].
    /// Split into this system as shared does not have ChatSystem access
    /// </summary>
    protected override void ReplayMessagesInSegment(Entity<TapeRecorderComponent> ent, TapeCassetteComponent tape, float segmentStart, float segmentEnd)
    {
        var voice = EnsureComp<VoiceOverrideComponent>(ent);
        var speech = EnsureComp<SpeechComponent>(ent);

        foreach (var message in tape.RecordedData)
        {
            // Arcane-Start
            if (message.AudibleCue)
                continue;
            // Arcane-End
            if (message.Timestamp < tape.CurrentPosition || message.Timestamp >= segmentEnd)
                continue;

            //Change the voice to match the speaker
            voice.NameOverride = message.Name ?? ent.Comp.DefaultName;
            // TODO: mimic the exact string chosen when the message was recorded
            var verb = message.Verb ?? SharedChatSystem.DefaultSpeechVerb;
            speech.SpeechVerb = ProtoMan.Index<SpeechVerbPrototype>(verb);
            //Play the message
            _chat.TrySendInGameICMessage(ent, message.Message, InGameICChatType.Speak, false,
                languageOverride: ProtoMan.Index(message.Language ?? tape.DefaultLanguage));
        }
    }

    /// <summary>
    /// Whenever someone speaks within listening range, record it to tape
    /// </summary>
    [SubscribeLocalEvent]
    private void OnListen(Entity<TapeRecorderComponent> ent, ref ListenEvent args)
    {
        // Arcane-Start
        if (!HasComp<TapeRemoteReceiverComponent>(ent)
            && CanHear(ent, args.Source, GetListenerRange(ent)))
            RecordSpeech(ent, args);
    }

    public void RecordSpeech(Entity<TapeRecorderComponent> ent, ListenEvent args)
    {
        // Arcane-End
        // mode should never be set when it isn't active but whatever
        if (ent.Comp.Mode != TapeRecorderMode.Recording || !HasComp<ActiveTapeRecorderComponent>(ent))
            return;

        // No feedback loops
        if (args.Source == ent.Owner)
            return;

        if (!TryGetTapeCassette(ent, out var cassette))
            return;

        // Arcane-Start
        if (args.IsRadioTransmission || !HasTapeCapacity(cassette.Comp) ||
            !ProtoMan.TryIndex(args.Language, out var languagePrototype) ||
            !languagePrototype.SpeechOverride.RequireSpeech)
            return;
        // Arcane-End

        // TODO: Handle "Someone" when whispering from far away, needs chat refactor

        //Handle someone using a voice changer
        var nameEv = new TransformSpeakerNameEvent(args.Source, Name(args.Source));
        RaiseLocalEvent(args.Source, nameEv);

        //Add a new entry to the tape
        var verb = _chat.GetSpeechVerb(args.Source, args.Message);
        var name = nameEv.VoiceName;
        var pos = cassette.Comp.CurrentPosition;
        var language = args.Language;
        cassette.Comp.Buffer.Add(new TapeCassetteRecordedMessage(pos, name, verb, args.Message, language));
        // Arcane-Start
        var recorded = new TapeRecordedEvent(ent);
        RaiseLocalEvent(args.Source, ref recorded);
        // Arcane-End
    }

    // Arcane-Start
    private float GetListenerRange(EntityUid entity)
        => TryComp<ActiveListenerComponent>(entity, out var listener) ? listener.Range : 0f;

    public bool CanHear(EntityUid endpoint, EntityUid source, float range)
    {
        if (range <= 0f || endpoint == source)
            return false;

        var receiver = _transform.GetMapCoordinates(endpoint);
        var origin = _transform.GetMapCoordinates(source);
        return _examine.InRangeUnOccluded(receiver, origin, range, predicate: null) &&
               _interaction.InRangeUnobstructed(receiver, origin, range, (CollisionGroup) Audio.OcclusionCollisionMask,
                   predicate: uid => uid == endpoint || uid == source);
    }

    private static bool HasTapeCapacity(TapeCassetteComponent cassette)
        => cassette.RecordedData.Count + cassette.Buffer.Count < MaxTapeEntries
           && cassette.CurrentPosition < cassette.MaxCapacity.TotalSeconds;

    private void OnAudibleSound(ref AudibleTapeEvent args)
    {
        if (args.Range <= 0f || Count<ActiveTapeRecorderComponent>() == 0)
            return;

        // The untyped lookup always uses this map's spatial index. Include held recorders
        // and route the same local candidates to remote microphones without a second search.
        _nearby.Clear();
        _lookup.GetEntitiesInRange(args.Source, args.Range, _nearby, LookupFlags.All | LookupFlags.Approximate);
        foreach (var uid in _nearby)
        {
            if (!TryComp<ActiveListenerComponent>(uid, out var listener) || Paused(uid))
                continue;

            if (!TryComp<TapeRecorderComponent>(uid, out var recorder))
            {
                RaiseLocalEvent(uid, ref args, broadcast: false);
                continue;
            }

            if (recorder.Mode == TapeRecorderMode.Recording && HasComp<ActiveTapeRecorderComponent>(uid) &&
                !HasComp<TapeRemoteReceiverComponent>(uid) &&
                CanHear(uid, args.Source, Math.Min(args.Range, listener.Range)))
                RecordSound((uid, recorder), args);
        }
    }

    public void RecordSound(Entity<TapeRecorderComponent> ent, AudibleTapeEvent args)
    {
        if (ent.Comp.Mode != TapeRecorderMode.Recording || !HasComp<ActiveTapeRecorderComponent>(ent)
            || !TryGetTapeCassette(ent, out var cassette) || !HasTapeCapacity(cassette.Comp))
            return;

        cassette.Comp.Buffer.Add(new TapeCassetteRecordedMessage(cassette.Comp.CurrentPosition,
            Loc.GetString("arcane-tape-sound-source"), SharedChatSystem.DefaultSpeechVerb,
            Loc.GetString(args.Transcript), cassette.Comp.DefaultLanguage) { AudibleCue = true });
    }
    // Arcane-End

    private void OnPrintMessage(Entity<TapeRecorderComponent> ent, ref PrintTapeRecorderMessage args)
    {
        var (uid, comp) = ent;

        if (comp.CooldownEndTime > Timing.CurTime)
            return;

        if (!TryGetTapeCassette(ent, out var cassette))
            return;

        comp.CooldownEndTime = Timing.CurTime + comp.PrintCooldown;

        var paper = Spawn(comp.PaperPrototype, Transform(ent).Coordinates);

        // Sorting list by time for overwrite order
        // TODO: why is this needed? why wouldn't it be stored in order
        var data = cassette.Comp.RecordedData;
        data.Sort((x,y) => x.Timestamp.CompareTo(y.Timestamp));

        // Looking if player's entity exists to give paper in its hand
        var player = args.Actor;
        if (Exists(player))
            _hands.PickupOrDrop(player, paper, checkActionBlocker: false);

        if (!TryComp<PaperComponent>(paper, out var paperComp))
            return;

        Audio.PlayPvs(comp.PrintSound, ent);

        _text.Clear();
        _text.AppendLine(Loc.GetString("tape-recorder-print-start-text"));
        _text.AppendLine();
        foreach (var message in cassette.Comp.RecordedData)
        {
            var name = message.Name ?? ent.Comp.DefaultName;
            var time = TimeSpan.FromSeconds((double) message.Timestamp);

            _text.AppendLine(Loc.GetString("tape-recorder-print-message-text",
                ("time", time.ToString(@"hh\:mm\:ss")),
                ("source", name),
                ("message", message.Message)));
        }
        _text.AppendLine();
        _text.Append(Loc.GetString("tape-recorder-print-end-text"));

        _paper.SetContent((paper, paperComp), _text.ToString());
    }
}

// Arcane-Start
/// <summary>Raised on the speaker after their speech is buffered by a tape recorder.</summary>
[ByRefEvent]
public readonly record struct TapeRecordedEvent(EntityUid Recorder);
// Arcane-End
