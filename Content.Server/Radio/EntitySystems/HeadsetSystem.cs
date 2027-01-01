// <Trauma>
using Content.Shared.Whitelist;
using Content.Trauma.Common.Language.Systems;
// </Trauma>
using Content.Shared.Chat;
using Content.Shared.Inventory.Events;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Radio.EntitySystems;
using Robust.Shared.Network;
using Robust.Shared.Player;

// Arcane-Start
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.Zombies;
// Arcane-End

namespace Content.Server.Radio.EntitySystems;

public sealed partial class HeadsetSystem : SharedHeadsetSystem
{
    // <Trauma>
    [Dependency] private CommonLanguageSystem _language = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    // </Trauma>
    [Dependency] private INetManager _netMan = default!;
    [Dependency] private RadioSystem _radio = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HeadsetComponent, RadioReceiveEvent>(OnHeadsetReceive);
        SubscribeLocalEvent<HeadsetComponent, EncryptionChannelsChangedEvent>(OnKeysChanged);

        SubscribeLocalEvent<WearingHeadsetComponent, EntitySpokeEvent>(OnSpeak);
    }

    private void OnKeysChanged(EntityUid uid, HeadsetComponent component, EncryptionChannelsChangedEvent args)
    {
        UpdateRadioChannels(uid, component, args.Component);
        // Arcane-Start
        if (component.IsEquipped)
            RefreshTypingIndicator(Transform(uid).ParentUid);
        // Arcane-End
    }

    private void UpdateRadioChannels(EntityUid uid, HeadsetComponent headset, EncryptionKeyHolderComponent? keyHolder = null)
    {
        // make sure to not add ActiveRadioComponent when headset is being deleted
        if (!headset.Enabled || MetaData(uid).EntityLifeStage >= EntityLifeStage.Terminating)
            return;

        if (!Resolve(uid, ref keyHolder))
            return;

        if (keyHolder.Channels.Count == 0)
            RemComp<ActiveRadioComponent>(uid);
        else
            EnsureComp<ActiveRadioComponent>(uid).Channels = new(keyHolder.Channels);
    }

    private void OnSpeak(EntityUid uid, WearingHeadsetComponent component, EntitySpokeEvent args)
    {
        // Arcane-Edit-Start: Share the real transmission eligibility test with typing.
        if (args.Channel == null || !TryGetTransmittingHeadset(uid, args.Channel, out var headset))
            return;

        _radio.SendRadioMessage(uid, args.Message, args.Channel, headset);
        args.Channel = null; // prevent duplicate messages from other listeners.
        // Arcane-Edit-End
    }

    // Arcane-Start
    /// <summary>
    /// Finds the actual enabled, correctly worn headset that can transmit on this channel.
    /// Does not send a radio message or query remote receivers.
    /// </summary>
    public bool TryGetTransmittingHeadset(EntityUid uid, RadioChannelPrototype channel, out EntityUid headset)
    {
        headset = default;
        if (!HasComp<WearingHeadsetComponent>(uid) || HasComp<ZombieComponent>(uid)
            || !_whitelist.IsWhitelistPassOrNull(channel.SendWhitelist, uid))
            return false;

        foreach (var worn in GetWornHeadsets(uid))
        {
            if (!TryComp(worn, out EncryptionKeyHolderComponent? keys) || !keys.Channels.Contains(channel.ID))
                continue;

            headset = worn.Owner;
            return true;
        }

        return false;
    }

    private void RefreshTypingIndicator(EntityUid wearer)
    {
        if (!Exists(wearer))
            return;

        var ev = new TypingIndicatorRefreshEvent();
        RaiseLocalEvent(wearer, ref ev);
    }
    // Arcane-End

    protected override void OnGotEquipped(EntityUid uid, HeadsetComponent component, GotEquippedEvent args)
    {
        base.OnGotEquipped(uid, component, args);
        if (component.IsEquipped && component.Enabled)
        {
            UpdateWearingHeadset(args.EquipTarget); // Arcane-Edit
            UpdateRadioChannels(uid, component);
        }
        RefreshTypingIndicator(args.EquipTarget); // Arcane
    }

    protected override void OnGotUnequipped(EntityUid uid, HeadsetComponent component, GotUnequippedEvent args)
    {
        base.OnGotUnequipped(uid, component, args);
        RemComp<ActiveRadioComponent>(uid);
        UpdateWearingHeadset(args.EquipTarget); // Arcane-Edit: the other ear may still have one
        RefreshTypingIndicator(args.EquipTarget); // Arcane
    }

    public void SetEnabled(EntityUid uid, bool value, HeadsetComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return;

        if (component.Enabled == value)
            return;

        component.Enabled = value;
        Dirty(uid, component);

        if (!value)
        {
            RemCompDeferred<ActiveRadioComponent>(uid);

            if (component.IsEquipped)
                UpdateWearingHeadset(Transform(uid).ParentUid); // Arcane-Edit
        }
        else if (component.IsEquipped)
        {
            UpdateWearingHeadset(Transform(uid).ParentUid); // Arcane-Edit
            UpdateRadioChannels(uid, component);
        }

        // Arcane-Start
        if (component.IsEquipped)
            RefreshTypingIndicator(Transform(uid).ParentUid);
        // Arcane-End
    }

    private void OnHeadsetReceive(EntityUid uid, HeadsetComponent component, ref RadioReceiveEvent args)
    {
        // TODO: change this when a code refactor is done
        // this is currently done this way because receiving radio messages on an entity otherwise requires that entity
        // to have an ActiveRadioComponent

        var parent = Transform(uid).ParentUid;
        if (HasComp<ZombieComponent>(parent)) // Arcane
            return;

        if (IsDuplicateReceive(uid, parent, args.Channel)) // Arcane
            return;

        if (parent.IsValid())
        {
            var relayEvent = new HeadsetRadioReceiveRelayEvent(args);
            RaiseLocalEvent(parent, ref relayEvent);
        }

        if (TryComp(parent, out ActorComponent? actor))
        // <Trauma> - check if the mob understands the language and choose the message to show
        {
            var canUnderstand = _language.CanUnderstand(parent, args.Language.ID);
            var msg = new MsgChatMessage
            {
                Message = canUnderstand ? args.OriginalChatMsg : args.LanguageObfuscatedChatMsg
            };
            _netMan.ServerSendMessage(msg, actor.PlayerSession.Channel);
        }
        // </Trauma>
    }
}
