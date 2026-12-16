using Content.Arcane.Shared.PdaMessenger;

namespace Content.Arcane.Server.PdaMessenger;

public sealed partial class PdaMessengerCartridgeSystem
{
    private void SetGroupIcon(Entity<PdaMessengerCartridgeComponent> messenger, EntityUid loader,
        EntityUid actor, string selfId, PdaMessengerIdComponent card, PdaMessengerSetGroupIcon request)
    {
        if (messenger.Comp.Server is not { } address ||
            !card.History.TryGetValue(request.ConversationId, out var group) ||
            !group.IsGroup || group.CreatorId != selfId ||
            request.Icon is { } icon && !Enum.IsDefined(icon) ||
            !CanPost(card, actor))
            return;

        var payload = new PdaMessengerMutationPayload
        {
            SenderId = selfId,
            ConversationId = group.Id,
            Action = PdaMessengerAction.SetGroupIcon,
            GroupIcon = request.Icon,
            Text = string.Empty,
        };
        _deviceNetwork.SendPacket(loader, address, ref payload, _prototype.Index(ServerFrequency).Frequency);
    }
}
