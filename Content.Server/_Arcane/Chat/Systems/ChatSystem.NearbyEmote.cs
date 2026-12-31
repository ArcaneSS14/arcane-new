using System.Linq;
using System.Numerics;
using Content.Arcane.Common.ServerProtection;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Eye;
using Content.Shared.Ghost.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Players.RateLimiting;
using Robust.Server.GameObjects;
using Robust.Shared.Console;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    [Dependency] private SharedTransformSystem _nearbyTransform = default!;
    [Dependency] private SharedContainerSystem _nearbyContainers = default!;
    [Dependency] private OccluderSystem _nearbyOccluder = default!;

    private const float NearbyEmoteRange = 3f;
    private static readonly Color NearbyEmoteColor = Color.FromHex("#DCC8FF");

    /// <summary>
    /// Sends a textual emote to directly nearby characters without broadcasting it to observers or recording a replay.
    /// </summary>
    public void TrySendNearbyEmote(ICommonSession player, string text, IConsoleShell shell)
    {
        if (player.AttachedEntity is not { Valid: true } source ||
            !IsNearbyEmoteParticipant(source) ||
            _chatManager.HandleRateLimit(player) != RateLimitStatus.Allowed ||
            !CanSendInGame(text, shell, player) ||
            !_actionBlocker.CanEmote(source))
            return;

        var message = SanitizeMessageReplaceWords(text.Trim());
        if (string.IsNullOrWhiteSpace(message))
            return;

        var identity = Identity.Entity(source, EntityManager);
        var name = FormattedMessage.EscapeText(Name(identity));
        var wrapped = Loc.GetString("chat-manager-entity-me-wrap-message",
            ("entityName", name),
            ("entity", identity),
            ("message", FormattedMessage.EscapeText(message)));

        var origin = _nearbyTransform.GetMapCoordinates(source);
        var recipients = new List<INetChannel> { player.Channel };
        if (origin.MapId != MapId.Nullspace)
        {
            foreach (var session in _playerManager.Sessions)
            {
                if (session == player || session.AttachedEntity is not { Valid: true } listener ||
                    !CanReceiveNearbyEmote(source, origin, listener))
                    continue;

                recipients.Add(session.Channel);
            }
        }

        _chatManager.ChatMessageToMany(ChatChannel.Emotes, message, wrapped, source, false, false,
            recipients, colorOverride: NearbyEmoteColor, author: player.UserId, suppressClientReplay: true);

        var ev = new EntityEmoteSentEvent(source);
        RaiseLocalEvent(ref ev);
        _adminLogger.Add(LogType.Chat, LogImpact.Low, $"Nearby emote from {source}: {message}");
    }

    /// <summary>
    /// Checks the physical recipient contract, independently of camera position or
    /// any expanded speech recipient list.
    /// </summary>
    public bool CanReceiveNearbyEmote(EntityUid source, EntityUid listener)
        => IsNearbyEmoteParticipant(source) &&
           CanReceiveNearbyEmote(source, _nearbyTransform.GetMapCoordinates(source), listener);

    private bool CanReceiveNearbyEmote(EntityUid source, MapCoordinates origin, EntityUid listener)
    {
        if (origin.MapId == MapId.Nullspace || !IsNearbyEmoteParticipant(listener) ||
            !TryComp<EyeComponent>(listener, out var viewer))
            return false;

        var destination = _nearbyTransform.GetMapCoordinates(listener);
        if (destination.MapId != origin.MapId ||
            Vector2.DistanceSquared(origin.Position, destination.Position) > NearbyEmoteRange * NearbyEmoteRange)
            return false;

        // Use the physical recipient's own eye visibility, never the session's
        // combined camera or remote-view subscriptions.
        var sourceMask = MetaData(source).VisibilityMask;
        if ((viewer.VisibilityMask & sourceMask) != sourceMask ||
            !_nearbyContainers.IsInSameOrTransparentContainer(listener, source))
            return false;

        // Also compare the full containing ancestry: a body can be parented to
        // another entity inside closed storage without itself being in its container.
        var sourceContainer = _nearbyContainers.GetContainingContainers(source).FirstOrDefault(c => !c.ShowContents);
        var listenerContainer = _nearbyContainers.GetContainingContainers(listener).FirstOrDefault(c => !c.ShowContents);
        return sourceContainer == listenerContainer &&
               _nearbyOccluder.InRangeUnoccluded(origin, destination, NearbyEmoteRange, ignoreTouching: false);
    }

    // Public stationary silicon chassis can be physical players without a MobState.
    private bool IsNearbyEmoteParticipant(EntityUid uid)
        => Exists(uid) && HasComp<MindContainerComponent>(uid) &&
           (HasComp<MobStateComponent>(uid) || HasComp<BorgChassisComponent>(uid)) &&
           !HasComp<GhostComponent>(uid) && !_mobStateSystem.IsDead(uid) &&
           (!TryComp<VisibilityComponent>(uid, out var visibility) ||
            (visibility.Layer & (int) VisibilityFlags.Normal) != 0);
}
