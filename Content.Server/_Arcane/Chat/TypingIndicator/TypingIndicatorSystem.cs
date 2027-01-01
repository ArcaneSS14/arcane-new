using Content.Server.Chat.Systems;
using Content.Server.Players.RateLimiting;
using Content.Server.Radio.EntitySystems;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.Cuffs.Components;
using Content.Shared.Eye;
using Content.Shared.Ghost.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Players.RateLimiting;
using Content.Shared.Speech.Muting;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.StatusIcon.Components;
using Content.Shared.Zombies;
using Content.Trauma.Common.CollectiveMind;
using Content.Trauma.Common.Language.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Chat.TypingIndicator;

public sealed partial class TypingIndicatorSystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private HeadsetSystem _headsets = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private SharedJobStatusSystem _jobStatus = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CommonLanguageSystem _language = default!;
    [Dependency] private PlayerRateLimitManager _rateLimit = default!;

    private static readonly ProtoId<TypingIndicatorPolicyPrototype> Policy = "default";
    private const string RateLimitKey = "TypingIndicator";

    private readonly record struct Presentation(TypingIndicatorState State, string Indicator, TypingIndicatorState RelayState);

    public override void Initialize()
    {
        base.Initialize();

        _rateLimit.Register(RateLimitKey, new RateLimitRegistration(CCVars.TypingIndicatorRatePeriod, CCVars.TypingIndicatorRateCount, null));
        Subs.CVar(_cfg, CCVars.ChatShowTypingIndicator, OnTypingEnabledChanged, true);
        SubscribeNetworkEvent<TypingChangedEvent>(OnTypingChanged);
        SubscribeLocalEvent<TypingIndicatorComponent, ComponentShutdown>(OnTypingShutdown);
        SubscribeLocalEvent<TypingIndicatorComponent, TypingIndicatorRefreshEvent>(OnRefresh);
        SubscribeLocalEvent<TypingIndicatorComponent, TypingIndicatorRelayChangedEvent>(OnRelayChanged);
        SubscribeLocalEvent<TypingIndicatorComponent, JobStatusUpdatedEvent>(OnJobStatusUpdated);
        SubscribeLocalEvent<TypingIndicatorComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<TypingIndicatorComponent, SleepStateChangedEvent>(OnSleepStateChanged);
        SubscribeLocalEvent<TypingIndicatorComponent, EntityZombifiedEvent>(OnZombified);
        SubscribeLocalEvent<TypingIndicatorComponent, EntInsertedIntoContainerMessage>(OnContainerInserted);
        SubscribeLocalEvent<TypingIndicatorComponent, EntRemovedFromContainerMessage>(OnContainerRemoved);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnTypingChanged(TypingChangedEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { Valid: true } source ||
            !TryComp<TypingIndicatorComponent>(source, out var typing) || GetNetEntity(source) != ev.Source)
            return;

        var ent = (source, typing);
        if (ev.State == TypingIndicatorState.None)
        {
            ClearRequest(ent);
            return;
        }

        if (!_cfg.GetCVar(CCVars.ChatShowTypingIndicator) ||
            ev.State is not (TypingIndicatorState.Idle or TypingIndicatorState.Typing) ||
            args.SenderSession.ContentData()?.Mind == null ||
            !ProtoMan.TryIndex(Policy, out var policy) ||
            !policy.Channels.TryGetValue(ev.Channel, out var mode) || mode == TypingIndicatorMode.None)
        {
            ClearRequest(ent);
            return;
        }

        var prefix = ev.Channel is ChatSelectChannel.Radio or ChatSelectChannel.CollectiveMind ? ev.Prefix : '\0';
        var key = prefix != '\0' && prefix != SharedChatSystem.RadioCommonPrefix ? char.ToLower(ev.PrefixKey) : '\0';
        var request = new TypingRequest(ev.State, ev.Channel, prefix, key);
        if (typing.Request == request)
            return;

        if (_rateLimit.CountAction(args.SenderSession, RateLimitKey) != RateLimitStatus.Allowed)
        {
            ClearRequest(ent);
            return;
        }

        typing.Request = request;
        Refresh(ent);
    }

    protected override void OnPlayerDetached(EntityUid uid, TypingIndicatorComponent component, PlayerDetachedEvent args)
    {
        base.OnPlayerDetached(uid, component, args);
        component.Request = null;
        Refresh((uid, component));
    }

    private void OnTypingShutdown(Entity<TypingIndicatorComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Request = null;
        ent.Comp.ReceivedRelays = null;
        UpdateSpeechRelay(ent, TypingIndicatorState.None);
        if (!TerminatingOrDeleted(ent.Owner))
            SetTypingIndicatorState(ent.Owner, TypingIndicatorState.None);
    }

    private void OnTypingEnabledChanged(bool enabled)
    {
        if (enabled)
            return;

        var query = AllEntityQuery<TypingIndicatorComponent>();
        while (query.MoveNext(out var uid, out var typing))
            ClearRequest((uid, typing));
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<TypingIndicatorPolicyPrototype>() && !args.WasModified<TypingIndicatorPrototype>())
            return;

        var query = AllEntityQuery<TypingIndicatorComponent>();
        while (query.MoveNext(out var uid, out var typing))
            RefreshActive((uid, typing));
    }

    private void OnRefresh(Entity<TypingIndicatorComponent> ent, ref TypingIndicatorRefreshEvent args)
        => RefreshActive(ent);

    private void OnJobStatusUpdated(Entity<TypingIndicatorComponent> ent, ref JobStatusUpdatedEvent args)
        => RefreshActive(ent, args.Card);

    private void OnMobStateChanged(Entity<TypingIndicatorComponent> ent, ref MobStateChangedEvent args)
        => RefreshActive(ent);

    private void OnSleepStateChanged(Entity<TypingIndicatorComponent> ent, ref SleepStateChangedEvent args)
        => RefreshActive(ent);

    private void OnZombified(Entity<TypingIndicatorComponent> ent, ref EntityZombifiedEvent args)
        => RefreshActive(ent);

    private void OnContainerInserted(EntityUid uid, TypingIndicatorComponent component, EntInsertedIntoContainerMessage args)
        => RefreshForContainerChange((uid, component), args.Entity, args.Container);

    private void OnContainerRemoved(EntityUid uid, TypingIndicatorComponent component, EntRemovedFromContainerMessage args)
        => RefreshForContainerChange((uid, component), args.Entity, args.Container);

    private void RefreshForContainerChange(Entity<TypingIndicatorComponent> ent, EntityUid changed, BaseContainer container)
    {
        if ((TryComp<CuffableComponent>(ent.Owner, out var cuffable) && container == cuffable.Container) ||
            (container.ID == StatusEffectContainerComponent.ContainerId && HasComp<MutedStatusEffectComponent>(changed)))
            RefreshActive(ent);
    }

    private void ClearRequest(Entity<TypingIndicatorComponent> ent)
    {
        if (ent.Comp.Request == null)
            return;

        ent.Comp.Request = null;
        Refresh(ent);
    }

    private void RefreshActive(Entity<TypingIndicatorComponent> ent, EntityUid? resolvedCard = null)
    {
        if (ent.Comp.Request != null || ent.Comp.ReceivedRelays != null)
            Refresh(ent, resolvedCard);
    }

    private void Refresh(Entity<TypingIndicatorComponent> ent, EntityUid? resolvedCard = null)
    {
        var source = ent.Owner;
        if (TerminatingOrDeleted(source))
            return;

        if ((ent.Comp.Request == null && ent.Comp.ReceivedRelays == null) ||
            !ProtoMan.TryIndex(Policy, out var policy))
        {
            SetTypingIndicatorState(source, TypingIndicatorState.None);
            UpdateSpeechRelay(ent, TypingIndicatorState.None);
            return;
        }

        var presentation = ent.Comp.Request is { } request
            ? ResolvePresentation(ent, request, policy, resolvedCard)
            : new Presentation(TypingIndicatorState.None, string.Empty, TypingIndicatorState.None);

        UpdateSpeechRelay(ent, presentation.RelayState);

        // A non-public body may have an actual speech relay (e.g. DarkWhisper),
        // but its own hidden physical marker must not advertise typing.
        var bodyPublic = !TryComp<VisibilityComponent>(source, out var visibility) ||
                         (visibility.Layer & (int) VisibilityFlags.Normal) != 0;
        if (!HasComp<GhostComponent>(source) && !bodyPublic)
            presentation = new Presentation(TypingIndicatorState.None, string.Empty, presentation.RelayState);

        if (bodyPublic && presentation.State == TypingIndicatorState.None && ent.Comp.ReceivedRelays is { } relays)
        {
            var state = TypingIndicatorState.None;
            foreach (var relay in relays.Values)
            {
                if ((int) relay > (int) state)
                    state = relay;
            }

            presentation = new Presentation(state, DepartmentIndicator(source, policy, resolvedCard), TypingIndicatorState.None);
        }

        SetTypingIndicatorState(source, presentation.State, presentation.Indicator);
    }

    private void UpdateSpeechRelay(Entity<TypingIndicatorComponent> ent, TypingIndicatorState state)
    {
        if (ent.Comp.SpeechRelay == state)
            return;

        ent.Comp.SpeechRelay = state;
        var ev = new TypingIndicatorUpdatedEvent(state);
        RaiseLocalEvent(ent.Owner, ref ev);
    }

    private void OnRelayChanged(Entity<TypingIndicatorComponent> ent, ref TypingIndicatorRelayChangedEvent args)
    {
        if (args.State == TypingIndicatorState.None)
        {
            if (ent.Comp.ReceivedRelays is not { } active || !active.Remove(args.Source))
                return;

            if (active.Count == 0)
                ent.Comp.ReceivedRelays = null;
        }
        else
        {
            (ent.Comp.ReceivedRelays ??= new())[args.Source] = args.State;
        }

        Refresh(ent);
    }

    private Presentation ResolvePresentation(Entity<TypingIndicatorComponent> ent, TypingRequest request, TypingIndicatorPolicyPrototype policy, EntityUid? resolvedCard)
    {
        var source = ent.Owner;
        var hidden = new Presentation(TypingIndicatorState.None, string.Empty, TypingIndicatorState.None);

        Presentation Ordinary(bool relay = false) => new(request.State, DepartmentIndicator(source, policy, resolvedCard),
            relay ? request.State : TypingIndicatorState.None);

        Presentation ExplicitMode(TypingIndicatorMode indicatorMode, ProtoId<TypingIndicatorPrototype> indicator)
        {
            if (indicatorMode == TypingIndicatorMode.Emote &&
                (!HasComp<HumanoidProfileComponent>(source) || ent.Comp.UseBodyForEmotes))
                indicator = ent.Comp.TypingIndicatorPrototype;

            return new Presentation(request.State, indicator.Id, TypingIndicatorState.None);
        }

        if (!_cfg.GetCVar(CCVars.ChatShowTypingIndicator) ||
            !policy.Channels.TryGetValue(request.Channel, out var mode) ||
            mode == TypingIndicatorMode.None)
            return hidden;

        // Deadchat is displayed only on actual, non-public ghosts, not living admins.
        if (HasComp<GhostComponent>(source))
        {
            if (request.Channel != ChatSelectChannel.Dead || mode != TypingIndicatorMode.Ordinary ||
                !TryComp<VisibilityComponent>(source, out var visibility) ||
                (visibility.Layer & (int) VisibilityFlags.Normal) != 0)
                return hidden;

            return new Presentation(request.State, string.Empty, TypingIndicatorState.None);
        }

        if (request.Channel == ChatSelectChannel.Dead || _mobState.IsDead(source))
            return hidden;

        if (request.Channel == ChatSelectChannel.CollectiveMind)
        {
            // Validate actual membership without allocating or modifying the real
            // sending path's collective mind numbers.
            if (mode != TypingIndicatorMode.Ordinary ||
                !_chat.TryProccessCollectiveMindMessage(source, request.PrefixText, out _, out var collective, quiet: true) ||
                collective == null ||
                !TryComp<CollectiveMindComponent>(source, out var membership) ||
                (!membership.CanUseInCrit && !_mobState.IsAlive(source)) ||
                !membership.Channels.Contains(collective.ID) ||
                !policy.CollectiveMinds.TryGetValue(collective.ID, out var collectiveMode) ||
                collectiveMode != TypingIndicatorMode.Ordinary)
                return hidden;

            return Ordinary();
        }

        if (request.Channel is ChatSelectChannel.Emotes or ChatSelectChannel.NearbyEmotes)
        {
            if (!_actionBlocker.CanEmote(source) &&
                (request.Channel == ChatSelectChannel.NearbyEmotes || !_chat.CheckIgnoreSpeechBlocker(source, false)))
                return hidden;

            return mode switch
            {
                TypingIndicatorMode.Ordinary => Ordinary(),
                TypingIndicatorMode.Emote => ExplicitMode(mode, policy.Emote),
                _ => hidden,
            };
        }

        if (!_actionBlocker.CanSpeak(source, quiet: true) && !_chat.CheckIgnoreSpeechBlocker(source, false))
            return hidden;

        if (request.Channel == ChatSelectChannel.Radio)
        {
            // Unknown/unavailable channel syntax degrades to ordinary, never green.
            if (!_chat.TryProcessRadioMessage(source, request.PrefixText, out _, out var channel, quiet: true) || channel == null)
                return Ordinary();

            var radioMode = policy.RadioChannels.TryGetValue(channel.ID, out var configuredMode)
                ? configuredMode : TypingIndicatorMode.Ordinary;
            if (!_chat.CanUseRadio(source, quiet: true))
                return Ordinary();

            var headsetAvailable = _headsets.TryGetTransmittingHeadset(source, channel, out _);
            if (radioMode == TypingIndicatorMode.None)
                return headsetAvailable || _radio.CanTransmitIntrinsic(source, channel) ? hidden : Ordinary();

            if (mode == TypingIndicatorMode.Radio && radioMode == TypingIndicatorMode.Radio && headsetAvailable)
                return ExplicitMode(mode, policy.Radio);

            // Intrinsic or hidden transmitters do not imply a public radio device.
            return Ordinary();
        }

        if (mode != TypingIndicatorMode.Ordinary ||
            request.Channel is not (ChatSelectChannel.Local or ChatSelectChannel.Whisper))
            return hidden;

        var language = _language.GetLanguage(source);
        if (policy.LanguageOverrides.TryGetValue(language.ID, out var languageMode))
        {
            // Non-local language routes are never represented by a special
            // indicator or forwarded as if they were normal local speech.
            return languageMode == TypingIndicatorMode.Ordinary ? Ordinary() : hidden;
        }

        return Ordinary(relay: !language.SpeechOverride.EmpathySpeech);
    }

    private string DepartmentIndicator(EntityUid source, TypingIndicatorPolicyPrototype policy, EntityUid? resolvedCard)
    {
        if (!HasComp<JobStatusComponent>(source))
            return string.Empty;

        // Reuse the exact card when called from the HUD's update event.
        Entity<IdCardComponent> card;
        if (resolvedCard is { } uid && TryComp<IdCardComponent>(uid, out var id))
            card = (uid, id);
        else if (!_jobStatus.TryGetStatusIdCard(source, out card))
            return string.Empty;

        return card.Comp.ShowDepartmentTypingIndicator &&
               policy.JobIcons.TryGetValue(card.Comp.JobIcon, out var indicator) ? indicator.Id : string.Empty;
    }
}
