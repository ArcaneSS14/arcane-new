// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chat;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.Popups;
using Robust.Shared.Timing;

namespace Content.Trauma.Shared.Wraith;

/// <summary>
/// Lets you talk through a selected target when you speak for a certain amount of seconds
/// </summary>
public sealed partial class DarkWhisperSystem : EntitySystem
{
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    /* // Arcane-Edit-Start: Typing presentation is owned by the validated typing system.
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EntityQuery<DarkWhisperComponent> _darkWhisperQuery = default!;
    */ // Arcane-Edit-End
    [Dependency] private SharedTypingIndicatorSystem _typingIndicators = default!; // Arcane

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DarkWhisperComponent, DarkWhisperEvent>(OnDarkWhisper);
        SubscribeLocalEvent<DarkWhisperComponent, EntitySpokeEvent>(OnDarkWhisperSpoke);

        // Arcane-Edit-Start: Use validated local relay and clear it when the component is removed.
        SubscribeLocalEvent<DarkWhisperComponent, TypingIndicatorUpdatedEvent>(OnTypingChanged);
        SubscribeLocalEvent<DarkWhisperComponent, ComponentShutdown>(OnDarkWhisperShutdown);
        // Arcane-Edit-End
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var eqe = EntityQueryEnumerator<DarkWhisperComponent>();
        while (eqe.MoveNext(out var uid, out var whisper))
        {
            if (!whisper.Active || whisper.AttachedEntity == null)
                continue;

            if (_timing.CurTime < whisper.NextUpdate)
                continue;

            _popup.PopupEntity(Loc.GetString("dark-whisper-end"), uid, uid, PopupType.MediumCaution);

            whisper.Active = false;

            SetTypingRelay(uid, whisper.AttachedEntity.Value, TypingIndicatorState.None); // Arcane-Edit: Clear only this relay

            whisper.AttachedEntity = null;
            Dirty(uid, whisper);
        }
    }

    private void OnDarkWhisper(Entity<DarkWhisperComponent> ent, ref DarkWhisperEvent args)
    {
        _popup.PopupEntity(Loc.GetString("dark-whisper-start"), ent.Owner, ent.Owner, PopupType.MediumCaution);
        _popup.PopupEntity(Loc.GetString("dark-whisper-target"), args.Target, args.Target, PopupType.MediumCaution);

        // Arcane-Start
        if (ent.Comp.AttachedEntity is { } previous && previous != args.Target)
            SetTypingRelay(ent.Owner, previous, TypingIndicatorState.None);
        // Arcane-End

        ent.Comp.NextUpdate = _timing.CurTime + ent.Comp.Update;
        ent.Comp.AttachedEntity = args.Target;
        ent.Comp.Active = true;
        Dirty(ent);

        SetTypingRelay(ent.Owner, args.Target, _typingIndicators.GetSpeechRelayState(ent.Owner)); // Arcane

        args.Handled = true;
    }

    private void OnDarkWhisperSpoke(Entity<DarkWhisperComponent> ent, ref EntitySpokeEvent args)
    {
        if (!ent.Comp.Active || ent.Comp.AttachedEntity is not {} attachedEntity)
            return;

        var message = args.Message;

        _chat.TrySendInGameICMessage(
            attachedEntity,
            message,
            InGameICChatType.Speak,
            hideChat: false,
            hideLog: false,
            shell: null,
            player: null,
            nameOverride: null,
            checkRadioPrefix: true,
            ignoreActionBlocker: true);
    }

    // Arcane-Edit-Start: Only validated ordinary speech may be mirrored onto a target.
    private void OnTypingChanged(Entity<DarkWhisperComponent> ent, ref TypingIndicatorUpdatedEvent ev)
    {
        if (ent.Comp.Active && ent.Comp.AttachedEntity is { } target)
            SetTypingRelay(ent.Owner, target, ev.RelayState);
    }

    private void OnDarkWhisperShutdown(Entity<DarkWhisperComponent> ent, ref ComponentShutdown args)
    {
        if (ent.Comp.AttachedEntity is { } target)
            SetTypingRelay(ent.Owner, target, TypingIndicatorState.None);
    }

    private void SetTypingRelay(EntityUid source, EntityUid target, TypingIndicatorState state)
    {
        if (!Exists(target))
            return;

        var ev = new TypingIndicatorRelayChangedEvent(source, state);
        RaiseLocalEvent(target, ref ev);
    }
    // Arcane-Edit-End
}
