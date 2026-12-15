using Content.Arcane.Shared.TapeRecorder;
using Content.Goobstation.Server.TapeRecorder;
using Content.Goobstation.Shared.TapeRecorder;
using Content.Shared._Arcane.TapeRecorder;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Arcane.Server.TapeRecorder;

public sealed partial class DetectiveBugSystem : EntitySystem
{
    [Dependency] private TapeRecorderSystem _recorder = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;

    private static readonly ProtoId<AccessLevelPrototype> Security = "Security";
    private const float HearingRange = 3f;
    private const float SignalRange = 18f;
    private readonly Dictionary<EntityUid, EntityUid> _receiversByBug = new();
    private readonly Dictionary<EntityUid, EntityUid> _bugsByReceiver = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<DetectiveBugComponent, InteractUsingEvent>(OnPair);
        SubscribeLocalEvent<DetectiveBugComponent, UseInHandEvent>(OnToggle);
        SubscribeLocalEvent<DetectiveBugComponent, ListenEvent>(OnListen);
        SubscribeLocalEvent<DetectiveBugComponent, ExaminedEvent>(OnExamineBug);
        SubscribeLocalEvent<TapeRemoteReceiverComponent, ExaminedEvent>(OnExamineReceiver);
        SubscribeLocalEvent<DetectiveBugComponent, EntityTerminatingEvent>(OnBugTerminating);
        SubscribeLocalEvent<TapeRemoteReceiverComponent, EntityTerminatingEvent>(OnReceiverTerminating);
        SubscribeLocalEvent<AudibleTapeEvent>(OnAudibleSound);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _receiversByBug.Clear();
            _bugsByReceiver.Clear();
        });
    }

    private void OnPair(Entity<DetectiveBugComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<TapeRemoteReceiverComponent>(args.Used)
            || !_hands.IsHolding(args.User, args.Used) || !_actions.CanInteract(args.User, ent)
            || !_interaction.InRangeUnobstructed(args.User, ent.Owner))
            return;

        args.Handled = true;
        if (!_access.FindAccessTags(args.User).Contains(Security))
        {
            _popup.PopupEntity(Loc.GetString("arcane-bug-no-access"), ent, args.User);
            return;
        }

        if (_receiversByBug.TryGetValue(ent, out var previousReceiver) && previousReceiver == args.Used)
        {
            UnpairBug(ent);
            _popup.PopupEntity(Loc.GetString("arcane-bug-unpaired"), ent, args.User);
            return;
        }

        UnpairReceiver(args.Used);
        UnpairBug(ent);
        _receiversByBug.Add(ent, args.Used);
        _bugsByReceiver.Add(args.Used, ent);
        _popup.PopupEntity(Loc.GetString("arcane-bug-paired"), ent, args.User);
    }

    private void OnToggle(Entity<DetectiveBugComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !_hands.IsHolding(args.User, ent) || !_actions.CanInteract(args.User, ent))
            return;

        args.Handled = true;
        ent.Comp.Enabled = !ent.Comp.Enabled;
        _popup.PopupEntity(Loc.GetString(ent.Comp.Enabled ? "arcane-bug-enabled" : "arcane-bug-disabled"), ent, args.User);
    }

    private void UnpairBug(EntityUid bug)
    {
        if (_receiversByBug.Remove(bug, out var receiver))
            _bugsByReceiver.Remove(receiver);
    }

    private void UnpairReceiver(EntityUid receiver)
    {
        if (_bugsByReceiver.Remove(receiver, out var bug))
            _receiversByBug.Remove(bug);
    }

    private void OnBugTerminating(Entity<DetectiveBugComponent> ent, ref EntityTerminatingEvent args) => UnpairBug(ent);
    private void OnReceiverTerminating(Entity<TapeRemoteReceiverComponent> ent, ref EntityTerminatingEvent args) => UnpairReceiver(ent);

    private bool HasSignal(Entity<DetectiveBugComponent> bug, EntityUid receiver)
    {
        if (!bug.Comp.Enabled || _containers.IsEntityInContainer(bug.Owner))
            return false;

        var from = Transform(bug);
        var to = Transform(receiver);
        return from.MapID != MapId.Nullspace && from.MapID == to.MapID
            && (_transform.GetWorldPosition(from) - _transform.GetWorldPosition(to)).LengthSquared() <= SignalRange * SignalRange;
    }

    private void OnExamineBug(Entity<DetectiveBugComponent> ent, ref ExaminedEvent args)
    {
        args.PushText(Loc.GetString(ent.Comp.Enabled ? "arcane-bug-enabled" : "arcane-bug-disabled"));
    }

    private void OnExamineReceiver(Entity<TapeRemoteReceiverComponent> ent, ref ExaminedEvent args)
    {
        var key = !_bugsByReceiver.TryGetValue(ent, out var bug) || !TryComp<DetectiveBugComponent>(bug, out var comp)
            ? "arcane-bug-unpaired"
            : HasSignal((bug, comp), ent) ? "arcane-bug-signal" : "arcane-bug-no-signal";
        args.PushText(Loc.GetString(key));
    }

    private void OnListen(Entity<DetectiveBugComponent> ent, ref ListenEvent args)
    {
        if (_receiversByBug.TryGetValue(ent, out var receiver) && HasSignal(ent, receiver)
            && TryComp<TapeRecorderComponent>(receiver, out var recorder)
            && _recorder.CanHear(ent, args.Source, HearingRange))
            _recorder.RecordSpeech((receiver, recorder), args);
    }

    private void OnAudibleSound(ref AudibleTapeEvent args)
    {
        foreach (var (bug, receiver) in _receiversByBug)
        {
            if (TryComp<DetectiveBugComponent>(bug, out var component) && HasSignal((bug, component), receiver)
                && TryComp<TapeRecorderComponent>(receiver, out var recorder)
                && _recorder.CanHear(bug, args.Source, Math.Min(HearingRange, args.Range)))
                _recorder.RecordSound((receiver, recorder), args);
        }
    }
}
