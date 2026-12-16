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
            request.ImageId is { } icon && !_gallery.Contains(loader, icon) ||
            !CanPost(card, actor))
            return;

        var payload = new PdaMessengerMutationPayload
        {
            SenderId = selfId,
            ConversationId = group.Id,
            Action = PdaMessengerAction.SetGroupIcon,
            GroupIconId = request.ImageId,
            Text = string.Empty,
        };
        _deviceNetwork.SendPacket(loader, address, ref payload, _prototype.Index(ServerFrequency).Frequency);
    }

    private bool CanFetchGroupIcon(PdaMessengerCartridgeComponent messenger, EntityUid loader, string userId, Guid imageId)
        => messenger.Server is { } address && EntityManager.System<PdaMessengerServerSystem>()
            .CanFetchGroupIcon(address, loader, userId, imageId);
}
