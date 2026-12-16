using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Arcane.Shared.PdaMessenger;
using Content.Shared.CartridgeLoader;
using Content.Shared.Database;
using Content.Shared.DeviceNetwork.Events;
using Content.Shared.PDA;

namespace Content.Arcane.Server.PdaMessenger;

public sealed partial class PdaMessengerCartridgeSystem
{
    private bool TryCard(EntityUid loader, [NotNullWhen(true)] out PdaMessengerIdComponent? card)
    {
        card = null;
        return TryComp<PdaComponent>(loader, out var pda)
               && pda.ContainedId is { } id && TryComp(id, out card) && card.UserId != null;
    }

    internal bool Blocks(EntityUid loader, string userId, string peerId)
        => !TryCard(loader, out var card) || card.UserId != userId || card.BlockedUserIds.Contains(peerId);

    internal bool IsViewing(EntityUid loader, string userId, string conversationId)
    {
        if (!TryComp<CartridgeLoaderComponent>(loader, out var device) ||
            device.ActiveProgram is not { } program ||
            !TryComp<PdaMessengerCartridgeComponent>(program, out var messenger) || messenger.User?.UserId != userId)
            return false;

        return IsReading((program, messenger), (loader, device), conversationId);
    }

    private bool CanPost(PdaMessengerIdComponent card, EntityUid actor)
    {
        if (GetSendBlock(actor) != null || _timing.CurTime < card.NextPost)
            return false;

        card.NextPost = _timing.CurTime + TimeSpan.FromMilliseconds(250);
        return true;
    }

    private static bool IsKnownPeer(PdaMessengerCartridgeComponent messenger, string userId, string peerId)
        => messenger.Contacts.Exists(contact => contact.UserId == peerId) ||
           messenger.History.TryGetValue(userId, out var history) &&
           (history.ContainsKey(PdaMessengerConversation.GetId(userId, peerId)) ||
            history.Values.Any(group => group.IsGroup &&
                group.Participants.Exists(participant => participant.UserId == peerId)));

    private static void PruneUnread(PdaMessengerCartridgeComponent messenger, PdaMessengerConversation conversation)
    {
        if (messenger.Unread.TryGetValue(conversation.Id, out var unread))
        {
            unread.RemoveWhere(id => !conversation.ContainsId(id));
            if (unread.Count == 0)
                messenger.Unread.Remove(conversation.Id);
        }

        if (messenger.OpenConversation == conversation.Id && messenger.FirstUnreadMessageId is { } first &&
            !conversation.ContainsId(first))
            messenger.FirstUnreadMessageId = null;
    }

    private static bool IsListedDirectThread(PdaMessengerCartridgeComponent messenger, string userId, string conversationId)
        => messenger.Contacts.Exists(peer => peer.UserId != userId &&
            PdaMessengerConversation.GetId(userId, peer.UserId) == conversationId);

    private void OpenThread(Entity<PdaMessengerCartridgeComponent> ent, EntityUid loader, string? id)
    {
        if (ent.Comp.User is not { } me)
            return;

        if (!TryGetConversation(ent, id, out var thread))
        {
            if (id == null || IsListedDirectThread(ent.Comp, me.UserId, id))
            {
                ent.Comp.OpenConversation = id;
                ent.Comp.FirstUnreadMessageId = null;
            }

            return;
        }

        ent.Comp.OpenConversation = thread.Id;
        ent.Comp.FirstUnreadMessageId = ent.Comp.Unread.Remove(thread.Id, out var unread) ? unread.Min() : null;

        if (ent.Comp.Server is not { } server ||
            !thread.Messages.Exists(post => post.SenderId != me.UserId && !post.IsRead))
            return;

        var payload = new PdaMessengerMutationPayload
        {
            SenderId = me.UserId,
            ConversationId = thread.Id,
            Text = string.Empty,
            MarkRead = true,
        };
        _deviceNetwork.SendPacket(loader, server, ref payload, _prototype.Index(ServerFrequency).Frequency);
    }

    private void CreateGroup(Entity<PdaMessengerCartridgeComponent> ent, EntityUid loader, EntityUid actor,
        string selfId, PdaMessengerIdComponent card, PdaMessengerCreateGroup request)
    {
        if (ent.Comp.Server is not { } server || request.Members.Count is 0 or >= PdaMessengerConversation.MaxGroupSize ||
            !PdaMessengerConversation.TryTitle(request.Title, out var title) || !CanPost(card, actor))
            return;

        var payload = new PdaMessengerGroupPayload
        {
            SenderId = selfId,
            Title = title,
            Members = request.Members,
        };
        var before = card.History.Count;
        _deviceNetwork.SendPacket(loader, server, ref payload, _prototype.Index(ServerFrequency).Frequency);
        if (card.History.Count > before)
        {
            _adminLog.Add(LogType.PdaInteract, LogImpact.Low,
                $"{ToPrettyString(actor):player} created PDA group {title} ({ent.Comp.OpenConversation}) with {request.Members.Count + 1} participants.");
        }
        else
            _popup.PopupEntity(Loc.GetString("pda-messenger-not-delivered"), loader, actor);
    }

    private void ExecuteCommand(Entity<PdaMessengerCartridgeComponent> ent, EntityUid loader, EntityUid actor,
        string selfId, PdaMessengerIdComponent card, PdaMessengerCommand command)
    {
        // The legacy immediate-forward opcode cannot bypass the confirmed transaction.
        if (command.Action == PdaMessengerAction.Forward)
            return;

        var id = command.ConversationId;
        if (command.Action == PdaMessengerAction.Unmute)
        {
            card.MutedConversationIds.Remove(id);
            return;
        }

        if (command.Action == PdaMessengerAction.Mute)
        {
            if (card.History.ContainsKey(id) ||
                ent.Comp.Contacts.Exists(peer => PdaMessengerConversation.GetId(selfId, peer.UserId) == id))
                card.MutedConversationIds.Add(id);
            return;
        }

        if (!card.History.TryGetValue(id, out var thread) ||
            !thread.Participants.Exists(member => member.UserId == selfId))
            return;

        if (command.Action == PdaMessengerAction.SaveImage)
        {
            var post = thread.Messages.Find(message => message.Id == command.MessageId);
            if (post.SenderId != null && post.GroupMembersAdded == null &&
                !card.BlockedUserIds.Contains(post.SenderId) && post.ImageId is { } image)
                _gallery.SaveFromChat(loader, actor, image);
            return;
        }

        if (ent.Comp.Server is not { } server || command.Text.Length > _config.GetCVar(ArcanePdaMessengerCVars.MaxMessageLength)
            || command.Action != PdaMessengerAction.Leave && !CanPost(card, actor))
            return;

        var payload = new PdaMessengerMutationPayload
        {
            SenderId = selfId,
            ConversationId = id,
            MessageId = command.MessageId,
            Action = command.Action,
            Text = command.Text,
            Reaction = command.Reaction,
        };
        _deviceNetwork.SendPacket(loader, server, ref payload, _prototype.Index(ServerFrequency).Frequency);
        if (command.Action == PdaMessengerAction.Edit && card.History.TryGetValue(id, out var fresh) &&
            fresh.Revision != thread.Revision)
        {
            _adminLog.Add(LogType.PdaInteract, LogImpact.Low,
                $"{ToPrettyString(actor):player} edited PDA message {command.MessageId} in {id}: {command.Text}");
        }
    }

    private void OnRefresh(Entity<CartridgeLoaderComponent> loader, ref DeviceNetworkPacketEvent<PdaMessengerRefreshPayload> args)
    {
        var data = args.Data;
        if (!HasComp<PdaMessengerServerComponent>(args.Sender) || !TryCard(loader, out var card) ||
            card.UserId != data.RecipientId)
            return;

        foreach (var messenger in GetMessengers(loader.Owner))
        {
            if (messenger.Comp.Server != args.SenderAddress || messenger.Comp.User?.UserId != data.RecipientId)
                continue;

            if (data.Conversation is { } thread)
            {
                card.History[thread.Id] = thread;
                PruneUnread(messenger.Comp, thread);
                if (data.Open)
                {
                    messenger.Comp.OpenConversation = thread.Id;
                    messenger.Comp.FirstUnreadMessageId = null;
                }
            }
            else
            {
                card.History.Remove(data.ConversationId);
                card.Unread.Remove(data.ConversationId);
                card.MutedConversationIds.Remove(data.ConversationId);
                if (messenger.Comp.OpenConversation == data.ConversationId)
                {
                    messenger.Comp.OpenConversation = null;
                    messenger.Comp.FirstUnreadMessageId = null;
                }
            }

            UpdateUi(messenger, loader.Owner);
        }
    }
}
