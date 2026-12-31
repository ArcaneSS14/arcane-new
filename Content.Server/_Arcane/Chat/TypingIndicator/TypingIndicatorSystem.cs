using System.Linq;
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
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Players;
using Content.Shared.Players.RateLimiting;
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

    private static readonly ProtoId<TypingIndicatorPolicyPrototype> Policy = "ArcaneTypingIndicators";
    private const string RateLimitKey = "TypingIndicator";

    private readonly Dictionary<EntityUid, TypingRequest> _requests = new();
    private readonly Dictionary<EntityUid, TypingIndicatorState> _speechRelays = new();
    private readonly Dictionary<EntityUid, Dictionary<EntityUid, TypingIndicatorState>> _receivedRelays = new();

    private readonly record struct TypingRequest(TypingIndicatorState State, ChatSelectChannel Channel, char Prefix, char Key)
    {
        public string PrefixText => Prefix == '\0' ? string.Empty
            : Key == '\0' ? Prefix.ToString() : string.Concat(Prefix.ToString(), Key.ToString());
    }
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
        SubscribeLocalEvent<TypingIndicatorComponent, DidEquipEvent>(OnEquipmentChanged);
        SubscribeLocalEvent<TypingIndicatorComponent, DidUnequipEvent>(OnEquipmentRemoved);
        SubscribeLocalEvent<TypingIndicatorComponent, EntInsertedIntoContainerMessage>(OnContainerInserted);
        SubscribeLocalEvent<TypingIndicatorComponent, EntRemovedFromContainerMessage>(OnContainerRemoved);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnTypingChanged(TypingChangedEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { Valid: true } source ||
            !HasComp<TypingIndicatorComponent>(source) || GetNetEntity(source) != ev.Source)
            return;

        if (ev.State == TypingIndicatorState.None)
        {
            ClearRequest(source);
            return;
        }

        if (!_cfg.GetCVar(CCVars.ChatShowTypingIndicator) ||
            ev.State is not (TypingIndicatorState.Idle or TypingIndicatorState.Typing) ||
            args.SenderSession.ContentData()?.Mind == null ||
            !ProtoMan.TryIndex(Policy, out var policy) ||
            !policy.Channels.TryGetValue(ev.Channel, out var mode) || mode == TypingIndicatorMode.None)
        {
            ClearRequest(source);
            return;
        }

        var prefix = ev.Channel is ChatSelectChannel.Radio or ChatSelectChannel.CollectiveMind ? ev.Prefix : '\0';
        var key = prefix != '\0' && prefix != SharedChatSystem.RadioCommonPrefix ? ev.PrefixKey : '\0';
        var request = new TypingRequest(ev.State, ev.Channel, prefix, key);
        if (_requests.TryGetValue(source, out var previous) && previous == request)
            return;

        if (_rateLimit.CountAction(args.SenderSession, RateLimitKey) != RateLimitStatus.Allowed)
        {
            ClearRequest(source);
            return;
        }

        _requests[source] = request;
        Refresh(source);
    }

    protected override void OnPlayerDetached(EntityUid uid, TypingIndicatorComponent component, PlayerDetachedEvent args)
    {
        base.OnPlayerDetached(uid, component, args);
        ClearRequest(uid);
    }

    private void OnTypingShutdown(Entity<TypingIndicatorComponent> ent, ref ComponentShutdown args)
    {
        _requests.Remove(ent.Owner);
        _receivedRelays.Remove(ent.Owner);
        UpdateSpeechRelay(ent.Owner, TypingIndicatorState.None);
        if (!TerminatingOrDeleted(ent.Owner))
            SetTypingIndicatorState(ent.Owner, TypingIndicatorState.None);
    }

    private void OnTypingEnabledChanged(bool enabled)
    {
        if (enabled)
            return;

        foreach (var source in _requests.Keys.ToArray())
            ClearRequest(source);
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<TypingIndicatorPolicyPrototype>())
            return;

        foreach (var source in _requests.Keys.Concat(_receivedRelays.Keys).Distinct().ToArray())
            Refresh(source);
    }

    private void OnRefresh(Entity<TypingIndicatorComponent> ent, ref TypingIndicatorRefreshEvent args)
        => Refresh(ent.Owner, args.ForceRelay);

    private void OnJobStatusUpdated(Entity<TypingIndicatorComponent> ent, ref JobStatusUpdatedEvent args)
        => Refresh(ent.Owner, resolvedCard: args.Card);

    private void OnMobStateChanged(Entity<TypingIndicatorComponent> ent, ref MobStateChangedEvent args)
        => Refresh(ent.Owner);

    private void OnSleepStateChanged(Entity<TypingIndicatorComponent> ent, ref SleepStateChangedEvent args)
        => Refresh(ent.Owner);

    private void OnZombified(Entity<TypingIndicatorComponent> ent, ref EntityZombifiedEvent args)
        => Refresh(ent.Owner);

    private void OnEquipmentChanged(EntityUid uid, TypingIndicatorComponent component, DidEquipEvent args)
    {
        if (!HasComp<JobStatusComponent>(uid))
            Refresh(uid);
    }

    private void OnEquipmentRemoved(EntityUid uid, TypingIndicatorComponent component, DidUnequipEvent args)
    {
        if (!HasComp<JobStatusComponent>(uid))
            Refresh(uid);
    }

    private void OnContainerInserted(EntityUid uid, TypingIndicatorComponent component, EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == StatusEffectContainerComponent.ContainerId ||
            TryComp<CuffableComponent>(uid, out var cuffable) && args.Container == cuffable.Container)
            Refresh(uid);
    }

    private void OnContainerRemoved(EntityUid uid, TypingIndicatorComponent component, EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == StatusEffectContainerComponent.ContainerId ||
            TryComp<CuffableComponent>(uid, out var cuffable) && args.Container == cuffable.Container)
            Refresh(uid);
    }

    private void ClearRequest(EntityUid source)
    {
        if (!_requests.Remove(source) && !_speechRelays.ContainsKey(source))
            return;

        Refresh(source, clearIfInactive: true);
    }

    private void Refresh(EntityUid source, bool forceRelay = false, EntityUid? resolvedCard = null, bool clearIfInactive = false)
    {
        var hasRequest = _requests.TryGetValue(source, out var request);
        var hasIncoming = _receivedRelays.TryGetValue(source, out var relays);
        if (!hasRequest && !hasIncoming && !_speechRelays.ContainsKey(source) && !clearIfInactive && !forceRelay)
            return;

        if (!Exists(source) || TerminatingOrDeleted(source) || !HasComp<TypingIndicatorComponent>(source))
            return;

        if (!ProtoMan.TryIndex(Policy, out var policy))
        {
            SetTypingIndicatorState(source, TypingIndicatorState.None);
            UpdateSpeechRelay(source, TypingIndicatorState.None, forceRelay);
            return;
        }

        var presentation = hasRequest
            ? ResolvePresentation(source, request, policy, resolvedCard)
            : new Presentation(TypingIndicatorState.None, string.Empty, TypingIndicatorState.None);

        UpdateSpeechRelay(source, presentation.RelayState, forceRelay);

        // A non-public body may have an actual speech relay (e.g. DarkWhisper),
        // but its own hidden physical marker must not advertise typing.
        var bodyPublic = !TryComp<VisibilityComponent>(source, out var visibility) ||
                         (visibility.Layer & (int) VisibilityFlags.Normal) != 0;
        if (!HasComp<GhostComponent>(source) && !bodyPublic)
            presentation = new Presentation(TypingIndicatorState.None, string.Empty, presentation.RelayState);

        if (bodyPublic && presentation.State == TypingIndicatorState.None && hasIncoming && relays != null)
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

    /// <summary>
    /// Server-only validated speech state used by existing holopad connections.
    /// </summary>
    public TypingIndicatorState GetSpeechRelayState(EntityUid source)
        => _speechRelays.GetValueOrDefault(source);

    private void UpdateSpeechRelay(EntityUid source, TypingIndicatorState state, bool force = false)
    {
        var previous = _speechRelays.GetValueOrDefault(source);
        if (previous == state && !force)
            return;

        if (state == TypingIndicatorState.None)
            _speechRelays.Remove(source);
        else
            _speechRelays[source] = state;

        var ev = new TypingIndicatorUpdatedEvent(state);
        RaiseLocalEvent(source, ref ev);
    }

    private void OnRelayChanged(Entity<TypingIndicatorComponent> ent, ref TypingIndicatorRelayChangedEvent args)
    {
        if (args.State == TypingIndicatorState.None)
        {
            if (!_receivedRelays.TryGetValue(ent.Owner, out var active) || !active.Remove(args.Source))
                return;

            if (active.Count == 0)
                _receivedRelays.Remove(ent.Owner);
        }
        else
        {
            if (!_receivedRelays.TryGetValue(ent.Owner, out var active))
            {
                active = new();
                _receivedRelays.Add(ent.Owner, active);
            }

            active[args.Source] = args.State;
        }

        Refresh(ent.Owner, clearIfInactive: true);
    }

    private Presentation ResolvePresentation(EntityUid source, TypingRequest request, TypingIndicatorPolicyPrototype policy, EntityUid? resolvedCard)
    {
        var hidden = new Presentation(TypingIndicatorState.None, string.Empty, TypingIndicatorState.None);

        Presentation Ordinary(bool relay = false) => new(request.State, DepartmentIndicator(source, policy, resolvedCard),
            relay ? request.State : TypingIndicatorState.None);

        Presentation ExplicitMode(TypingIndicatorMode indicatorMode, ProtoId<TypingIndicatorPrototype> indicator)
        {
            if (TryComp<TypingIndicatorComponent>(source, out var typing) &&
                typing.UseBodyForModes?.Contains(indicatorMode) == true)
                indicator = typing.TypingIndicatorPrototype;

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
