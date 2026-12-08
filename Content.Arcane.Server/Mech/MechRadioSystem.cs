using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Arcane.Shared.Mech;
using Content.Server.Mech.Systems;
using Content.Server.Radio.EntitySystems;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Mech;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.Equipment.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Content.Shared.Whitelist;
using Content.Shared.Zombies;
using Content.Trauma.Common.Language.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Arcane.Server.Mech;

public sealed partial class MechRadioSystem : EntitySystem
{
    [Dependency] private MechSystem _mechs = default!;
    [Dependency] private RadioSystem _radios = default!;
    [Dependency] private HeadsetSystem _headsets = default!;
    [Dependency] private CommonLanguageSystem _language = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private INetManager _network = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MechRadioComponent, MechEquipmentInsertedEvent>(OnInstall);
        SubscribeLocalEvent<MechRadioComponent, MechEquipmentRemovedEvent>(OnRemove);
        SubscribeLocalEvent<MechRadioComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<MechRadioComponent, EncryptionChannelsChangedEvent>(OnKeys);
        SubscribeLocalEvent<MechRadioComponent, RadioReceiveEvent>(OnReceive);
        SubscribeLocalEvent<MechRadioComponent, MechEquipmentUiStateReadyEvent>(OnState);
        SubscribeLocalEvent<MechRadioComponent, MechEquipmentUiMessageRelayEvent>(OnMessage);
        SubscribeLocalEvent<MechPilotComponent, EntitySpokeEvent>(OnSpeak, before: [typeof(HeadsetSystem)]);
    }

    private void OnInstall(Entity<MechRadioComponent> ent, ref MechEquipmentInsertedEvent args)
        => RefreshReceiver(ent);

    private void OnRemove(Entity<MechRadioComponent> ent, ref MechEquipmentRemovedEvent args)
        => RemComp<ActiveRadioComponent>(ent);

    private void OnShutdown(Entity<MechRadioComponent> ent, ref ComponentShutdown args)
        => RemComp<ActiveRadioComponent>(ent);

    private void OnKeys(Entity<MechRadioComponent> ent, ref EncryptionChannelsChangedEvent args)
    {
        RefreshReceiver(ent);
        if (TryGetHost(ent, out var host, out var mech))
            _mechs.UpdateUserInterface(host, mech);
    }

    private void RefreshReceiver(Entity<MechRadioComponent> ent)
    {
        if (!TryComp<EncryptionKeyHolderComponent>(ent, out var keys))
            ent.Comp.Channel = null;
        else if (ent.Comp.Channel is not { } current || !keys.Channels.Contains(current))
            ent.Comp.Channel = keys.Channels.Count == 0 ? (ProtoId<RadioChannelPrototype>?) null : keys.Channels.OrderBy(c => c.Id, StringComparer.Ordinal).First();

        if (ent.Comp.Channel is not { } channel || !ent.Comp.Receive || !TryGetHost(ent, out _, out _))
        {
            RemComp<ActiveRadioComponent>(ent);
            return;
        }

        var receiver = EnsureComp<ActiveRadioComponent>(ent);
        receiver.Channels.Clear();
        receiver.Channels.Add(channel);
    }

    private void OnState(Entity<MechRadioComponent> ent, ref MechEquipmentUiStateReadyEvent args)
    {
        if (!TryComp<EncryptionKeyHolderComponent>(ent, out var keys))
            return;

        args.States.Add(GetNetEntity(ent), new MechRadioUiState(ent.Comp.Receive, ent.Comp.Broadcast,
            ent.Comp.Channel, keys.Channels.OrderBy(c => c.Id, StringComparer.Ordinal).ToArray()));
    }

    private void OnMessage(Entity<MechRadioComponent> ent, ref MechEquipmentUiMessageRelayEvent args)
    {
        if (args.Message is not MechRadioCommandMessage message || !TryGetHost(ent, out var host, out var mech) ||
            mech.Energy <= 0 || mech.PilotSlot.ContainedEntity != message.Actor ||
            !_mobs.IsAlive(message.Actor) || !_actionBlocker.CanComplexInteract(message.Actor))
            return;

        switch (message.Command)
        {
            case MechRadioCommand.ToggleReceiver:
                ent.Comp.Receive = !ent.Comp.Receive;
                break;
            case MechRadioCommand.ToggleMicrophone:
                ent.Comp.Broadcast = !ent.Comp.Broadcast;
                break;
            case MechRadioCommand.SetChannel when message.Channel is { } channel &&
                TryComp<EncryptionKeyHolderComponent>(ent, out var keys) && keys.Channels.Contains(channel):
                ent.Comp.Channel = channel;
                break;
            default:
                return;
        }

        RefreshReceiver(ent);
        _mechs.UpdateUserInterface(host, mech);
    }

    private void OnReceive(Entity<MechRadioComponent> ent, ref RadioReceiveEvent args)
    {
        if (!ent.Comp.Receive || ent.Comp.Channel?.Id != args.Channel.ID ||
            !TryGetHost(ent, out _, out var mech) || mech.Energy <= 0 ||
            mech.PilotSlot.ContainedEntity is not { } pilot || !_mobs.IsAlive(pilot) ||
            HasComp<ZombieComponent>(pilot) || !TryComp<ActorComponent>(pilot, out var actor) ||
            _headsets.HasActiveWornReceiver(pilot, args.Channel))
            return;

        // A second installed radio tuned to the same channel must not repeat the message.
        foreach (var equipment in mech.EquipmentContainer.ContainedEntities)
        {
            if (equipment == ent.Owner)
                break;

            if (TryComp<MechRadioComponent>(equipment, out var other) && other.Receive &&
                other.Channel?.Id == args.Channel.ID && HasComp<ActiveRadioComponent>(equipment))
                return;
        }

        var relay = new HeadsetRadioReceiveRelayEvent(args);
        RaiseLocalEvent(pilot, ref relay);
        var message = new MsgChatMessage
        {
            Message = _language.CanUnderstand(pilot, args.Language.ID)
                ? args.OriginalChatMsg
                : args.LanguageObfuscatedChatMsg,
        };
        _network.ServerSendMessage(message, actor.PlayerSession.Channel);
    }

    private void OnSpeak(Entity<MechPilotComponent> pilot, ref EntitySpokeEvent args)
    {
        if (HasComp<ZombieComponent>(pilot) || !TryComp<MechComponent>(pilot.Comp.Mech, out var mech) ||
            mech.PilotSlot.ContainedEntity != pilot.Owner || mech.Broken || mech.Integrity <= 0 || mech.Energy <= 0)
            return;

        if (args.Channel is { } requested && _headsets.HasActiveWornReceiver(pilot, requested))
            return;

        foreach (var equipment in mech.EquipmentContainer.ContainedEntities)
        {
            if (!TryComp<MechRadioComponent>(equipment, out var radio) ||
                radio.Channel is not { } id || !ProtoMan.TryIndex(id, out var channel) ||
                !TryComp<EncryptionKeyHolderComponent>(equipment, out var keys) || !keys.Channels.Contains(id) ||
                !_whitelist.IsWhitelistPassOrNull(channel.SendWhitelist, pilot) ||
                (args.Channel is { } explicitChannel ? explicitChannel.ID != id.Id : !radio.Broadcast))
                continue;

            _radios.SendRadioMessage(pilot, args.Message, channel, equipment, language: args.Language);
            args.Channel = null;
            return;
        }
    }

    private bool TryGetHost(EntityUid uid, out EntityUid host, [NotNullWhen(true)] out MechComponent? mech)
    {
        host = default;
        mech = null;
        if (!TryComp<MechEquipmentComponent>(uid, out var equipment) || equipment.EquipmentOwner is not { } owner ||
            TerminatingOrDeleted(owner) || !TryComp(owner, out mech) || mech.Broken || mech.Integrity <= 0 ||
            !mech.EquipmentContainer.Contains(uid))
            return false;

        host = owner;
        return true;
    }
}
