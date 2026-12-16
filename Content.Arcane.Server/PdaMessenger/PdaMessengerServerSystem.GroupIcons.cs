using Content.Arcane.Server.NanoGallery;
using Content.Arcane.Shared.PdaMessenger;
using Content.Shared.DeviceNetwork.Components;

namespace Content.Arcane.Server.PdaMessenger;

public sealed partial class PdaMessengerServerSystem
{
    [Dependency] private NanoGallerySystem _groupIconGallery = default!;

    private bool TrySetGroupIcon(PdaMessengerConversation conversation, EntityUid loader, string userId, Guid? imageId)
    {
        if (!conversation.IsGroup || conversation.CreatorId != userId ||
            conversation.GroupIconId == imageId ||
            imageId is { } icon && !_groupIconGallery.Contains(loader, icon))
            return false;

        conversation.GroupIconId = imageId;
        conversation.Revision++;
        return true;
    }

    // Sidebar requests may target a group that the user has not opened. Authorize from the live
    // station relay, not from a possibly stale conversation snapshot cached on their ID card.
    internal bool CanFetchGroupIcon(string address, EntityUid loader, string userId, Guid imageId)
    {
        var query = EntityQueryEnumerator<PdaMessengerServerComponent, DeviceNetworkComponent>();
        while (query.MoveNext(out var uid, out var relay, out var device))
        {
            if (device.Address != address || !CanHandlePackets((uid, relay)) ||
                !relay.Directory.TryGetValue(userId, out var sender) || sender.Loader != loader ||
                !relay.UserConversations.TryGetValue(userId, out var conversationIds))
                continue;

            foreach (var id in conversationIds)
            {
                if (relay.Conversations.TryGetValue(id, out var group) && group.IsGroup &&
                    group.GroupIconId == imageId && group.Participants.Exists(member => member.UserId == userId))
                    return true;
            }
        }

        return false;
    }
}
