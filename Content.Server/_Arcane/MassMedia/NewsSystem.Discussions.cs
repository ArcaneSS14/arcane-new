using System.Linq;
using Content.Server.MassMedia.Components;
using Content.Shared._Arcane.MassMedia;
using Content.Shared.CartridgeLoader;
using Content.Shared.CartridgeLoader.Cartridges;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.MassMedia.Components;
using Content.Shared.MassMedia.Systems;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Server.MassMedia.Systems;

public sealed partial class NewsSystem
{
    [Dependency] private ISharedPlayerManager _discussionPlayers = default!;

    private int _nextDiscussionArticle;
    private readonly Dictionary<int, Discussion> _discussions = new();
    private readonly Dictionary<DiscussionViewer, int> _openDiscussions = new();
    private readonly Dictionary<NetUserId, (TimeSpan Until, int Used, TimeSpan NextPost)> _discussionLimits = new();

    private readonly record struct DiscussionViewer(EntityUid Device, EntityUid Actor, Enum Key);
    private readonly record struct DiscussionWatch(NetUserId User, EntityUid Station, EntityUid? Cartridge, int Page);

    private sealed class Discussion
    {
        public readonly List<NewsDiscussionComment> Comments = new();
        public readonly int[] Counts = new int[NewsDiscussionLimits.ReactionCount];
        public readonly Dictionary<NetUserId, byte> Reactions = new();
        public readonly Dictionary<DiscussionViewer, DiscussionWatch> Viewers = new();
        public int NextComment;
        public bool Locked;
    }

    private void InitializeDiscussions()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ =>
        {
            _discussions.Clear();
            _openDiscussions.Clear();
            _discussionLimits.Clear();
        });
        SubscribeLocalEvent<NewsDiscussionViewerComponent, BoundUIClosedEvent>(OnDiscussionReaderClosed);
        SubscribeLocalEvent<NewsReaderCartridgeComponent, CartridgeDeactivatedEvent>(OnDiscussionReaderDeactivated);
    }

    private void OnDiscussionReaderClosed(Entity<NewsDiscussionViewerComponent> ent, ref BoundUIClosedEvent ev)
    {
        StopWatchingDiscussion(new DiscussionViewer(ent, ev.Actor, ev.UiKey));
    }

    private void OnDiscussionReaderDeactivated(Entity<NewsReaderCartridgeComponent> ent, ref CartridgeDeactivatedEvent ev)
    {
        var key = ev.Loader.Comp.UiKey;
        foreach (var actor in _ui.GetActors(ev.Loader.Owner, key))
            StopWatchingDiscussion(new DiscussionViewer(ev.Loader.Owner, actor, key));
    }

    private void OnDiscussionWriterClosed(Entity<NewsWriterComponent> ent, ref BoundUIClosedEvent ev)
    {
        StopWatchingDiscussion(new DiscussionViewer(ent, ev.Actor, ev.UiKey));
    }

    /// <summary>
    /// Assigns a stable ID on demand, including articles preconfigured on a station.
    /// </summary>
    private NewsArticle EnsureDiscussionId(List<NewsArticle> articles, int index)
    {
        var article = articles[index];
        if (article.DiscussionId == 0)
        {
            article.DiscussionId = ++_nextDiscussionArticle;
            articles[index] = article;
        }

        return article;
    }

    private void RemoveDiscussion(int articleId)
    {
        if (!_discussions.Remove(articleId, out var discussion))
            return;

        foreach (var viewer in discussion.Viewers.Keys)
            _openDiscussions.Remove(viewer);
    }

    private void StopWatchingDiscussion(DiscussionViewer viewer)
    {
        if (_openDiscussions.Remove(viewer, out var articleId) &&
            _discussions.TryGetValue(articleId, out var old))
            old.Viewers.Remove(viewer);
    }

    private void OnReaderDiscussion(Entity<NewsReaderCartridgeComponent> ent, NewsReaderDiscussionMessage message)
    {
        if (!TryGetEntity(message.LoaderUid, out var loaderUid) ||
            !TryComp<CartridgeLoaderComponent>(loaderUid, out var loader) ||
            loader.ActiveProgram != ent.Owner ||
            !TryComp<CartridgeComponent>(ent, out var cartridge) || cartridge.LoaderUid != loaderUid)
            return;

        var viewer = new DiscussionViewer(loaderUid.Value, message.Actor, loader.UiKey);
        var request = message.Request;
        if (request == null || request.Action is not (NewsDiscussionAction.Open or NewsDiscussionAction.Close or
            NewsDiscussionAction.Post or NewsDiscussionAction.SetReaction))
            return;

        if (request.Action == NewsDiscussionAction.Close)
        {
            StopWatchingDiscussion(viewer);
            return;
        }

        if (_station.GetOwningStation(loaderUid.Value) is not { } station ||
            !TryComp<StationNewsComponent>(station, out var news) ||
            (uint)ent.Comp.ArticleNumber >= (uint)news.Articles.Count)
            return;

        var article = news.Articles[ent.Comp.ArticleNumber];
        if (article.DiscussionId != request.ArticleId)
            return;

        DispatchDiscussion(viewer, station, ent, article, request);
    }

    private void OnWriterDiscussion(Entity<NewsWriterComponent> ent, ref NewsWriterDiscussionMessage message)
    {
        var viewer = new DiscussionViewer(ent, message.Actor, NewsWriterUiKey.Key);
        var request = message.Request;
        if (request == null || request.Action is not (NewsDiscussionAction.Open or NewsDiscussionAction.Close or
            NewsDiscussionAction.SetLocked or NewsDiscussionAction.DeleteComment))
            return;

        if (request.Action == NewsDiscussionAction.Close)
        {
            StopWatchingDiscussion(viewer);
            return;
        }

        // The console can be read by anyone who can open its UI; mutation still requires publication access.
        if (request.Action != NewsDiscussionAction.Open && !CanUse(message.Actor, ent))
            return;

        if (_station.GetOwningStation(ent) is not { } station ||
            !TryComp<StationNewsComponent>(station, out var news))
            return;

        foreach (var article in news.Articles)
        {
            if (article.DiscussionId != request.ArticleId)
                continue;

            DispatchDiscussion(viewer, station, null, article, request);
            return;
        }
    }

    private void DispatchDiscussion(DiscussionViewer viewer, EntityUid station, EntityUid? cartridge,
        NewsArticle article, NewsDiscussionRequest request)
    {
        if (request.ArticleId <= 0 ||
            !_ui.IsUiOpen(viewer.Device, viewer.Key, viewer.Actor) ||
            !_discussionPlayers.TryGetSessionByEntity(viewer.Actor, out var session))
            return;

        var user = session.UserId;
        if (!TakeDiscussionRequest(user, request.Action == NewsDiscussionAction.Post))
        {
            // Bound rejection replies as well as requests. The client can retry after a silent drop.
            if (request.Action == NewsDiscussionAction.Open &&
                _discussionLimits.TryGetValue(user, out var openLimit) && openLimit.Used == 15)
            {
                _ui.ServerSendUiMessage(viewer.Device, viewer.Key,
                    new NewsDiscussionUpdateMessage(request.ArticleId, 0, 0, false, [], 0, null, false,
                        openResult: NewsDiscussionOpenResult.RateLimited), viewer.Actor);
            }
            else if (request.Action == NewsDiscussionAction.Post &&
                _discussionLimits.TryGetValue(user, out var limit) && limit.Used < 16 &&
                _discussions.TryGetValue(request.ArticleId, out var current) &&
                current.Viewers.TryGetValue(viewer, out var existing))
                SendDiscussion(viewer, request.ArticleId, current, existing, false, NewsDiscussionPostResult.RateLimited,
                    submissionId: request.SubmissionId);
            return;
        }

        if (request.Action == NewsDiscussionAction.Open)
        {
            StopWatchingDiscussion(viewer);
            if (!_discussions.TryGetValue(request.ArticleId, out var opened))
                _discussions[request.ArticleId] = opened = new Discussion();

            var watch = new DiscussionWatch(user, station, cartridge, Math.Clamp(request.Value, 0,
                Math.Min((NewsDiscussionLimits.CommentsPerArticle - 1) / NewsDiscussionLimits.PageSize,
                    Math.Max(0, opened.Comments.Count - 1) / NewsDiscussionLimits.PageSize)));
            EnsureComp<NewsDiscussionViewerComponent>(viewer.Device);
            opened.Viewers[viewer] = watch;
            _openDiscussions[viewer] = request.ArticleId;
            SendDiscussion(viewer, request.ArticleId, opened, watch, true, openResult: NewsDiscussionOpenResult.Loaded);
            return;
        }

        if (!_discussions.TryGetValue(request.ArticleId, out var discussion) ||
            !discussion.Viewers.TryGetValue(viewer, out var currentWatch))
            return;

        switch (request.Action)
        {
            case NewsDiscussionAction.SetReaction:
                if ((uint)request.Value >= NewsDiscussionLimits.ReactionCount)
                    return;

                var bit = (byte)(1 << request.Value);
                var previous = discussion.Reactions.GetValueOrDefault(user);
                var next = request.Enabled ? (byte)(previous | bit) : (byte)(previous & ~bit);
                if (previous == next)
                    return;

                if (next == 0)
                    discussion.Reactions.Remove(user);
                else
                    discussion.Reactions[user] = next;

                discussion.Counts[request.Value] += request.Enabled ? 1 : -1;
                PublishDiscussion(request.ArticleId, discussion, false);
                break;

            case NewsDiscussionAction.Post:
                var text = request.Text;
                if (discussion.Locked || discussion.Comments.Count >= NewsDiscussionLimits.CommentsPerArticle ||
                    text is null || text.Length > NewsDiscussionLimits.CommentLength || string.IsNullOrWhiteSpace(text))
                {
                    SendDiscussion(viewer, request.ArticleId, discussion, currentWatch, false, NewsDiscussionPostResult.Unavailable,
                        submissionId: request.SubmissionId);
                    return;
                }

                text = text.Trim();
                var author = _identity.GetEntityIdentitySnapshot(viewer.Actor);
                discussion.Comments.Add(new NewsDiscussionComment(++discussion.NextComment, author.Name ?? string.Empty,
                    text, _ticker.RoundDuration(), author));
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"{ToPrettyString(viewer.Actor):actor} commented on news article {article.Title}: {text}");
                discussion.Viewers[viewer] = currentWatch with { Page = 0 };
                PublishDiscussion(request.ArticleId, discussion, true, viewer, request.SubmissionId);
                break;

            case NewsDiscussionAction.SetLocked:
                if (discussion.Locked == request.Enabled)
                    return;

                discussion.Locked = request.Enabled;
                _adminLogger.Add(LogType.Chat, LogImpact.Low,
                    $"{ToPrettyString(viewer.Actor):actor} set discussion lock to {request.Enabled} on news article {article.Title}");
                PublishDiscussion(request.ArticleId, discussion, false);
                break;

            case NewsDiscussionAction.DeleteComment:
                var index = discussion.Comments.FindIndex(comment => comment.Id == request.Value);
                if (index < 0)
                    return;

                var deleted = discussion.Comments[index];
                discussion.Comments.RemoveAt(index);
                _adminLogger.Add(LogType.Chat, LogImpact.Medium,
                    $"{ToPrettyString(viewer.Actor):actor} deleted news comment by {deleted.AuthorIdentity?.Localize() ?? deleted.Author} on {article.Title}: {deleted.Text}");
                PublishDiscussion(request.ArticleId, discussion, true);
                break;
        }
    }

    private bool TakeDiscussionRequest(NetUserId user, bool post)
    {
        var now = _timing.RealTime;
        var limit = _discussionLimits.GetValueOrDefault(user);
        if (limit.Until <= now)
            limit = (now + TimeSpan.FromSeconds(2), 0, limit.NextPost);

        // Saturate to avoid overflow and allow only bounded feedback after the limit.
        limit.Used = Math.Min(16, limit.Used + 1);
        var allowed = limit.Used <= 14 && (!post || limit.NextPost <= now);
        if (allowed && post)
            limit.NextPost = now + TimeSpan.FromSeconds(2);

        _discussionLimits[user] = limit;
        return allowed;
    }

    private void PublishDiscussion(int articleId, Discussion discussion, bool includeComments, DiscussionViewer? postedBy = null,
        Guid submissionId = default)
    {
        Dictionary<int, NewsDiscussionComment[]>? pages = includeComments ? new() : null;
        // The snapshot also allows removal of closed, deactivated or moved viewers during iteration.
        foreach (var (viewer, watch) in discussion.Viewers.ToArray())
        {
            if (!CanReceiveDiscussion(viewer, watch, articleId))
            {
                StopWatchingDiscussion(viewer);
                continue;
            }

            var page = Math.Min(watch.Page, Math.Max(0, discussion.Comments.Count - 1) / NewsDiscussionLimits.PageSize);
            var activeWatch = watch;
            if (watch.Page != page)
                discussion.Viewers[viewer] = activeWatch = watch with { Page = page };

            SendDiscussion(viewer, articleId, discussion, activeWatch, includeComments,
                viewer == postedBy ? NewsDiscussionPostResult.Posted : NewsDiscussionPostResult.None, pages,
                submissionId: viewer == postedBy ? submissionId : default);
        }
    }

    private bool CanReceiveDiscussion(DiscussionViewer viewer, DiscussionWatch watch, int articleId)
    {
        if (!_ui.IsUiOpen(viewer.Device, viewer.Key, viewer.Actor) ||
            _station.GetOwningStation(viewer.Device) != watch.Station)
            return false;

        if (watch.Cartridge is not { } cartridge)
            return true;

        return TryComp<CartridgeLoaderComponent>(viewer.Device, out var loader) &&
            loader.ActiveProgram == cartridge &&
            TryComp<NewsReaderCartridgeComponent>(cartridge, out var reader) &&
            TryComp<StationNewsComponent>(watch.Station, out var station) &&
            (uint)reader.ArticleNumber < (uint)station.Articles.Count &&
            station.Articles[reader.ArticleNumber].DiscussionId == articleId;
    }

    private void SendDiscussion(DiscussionViewer viewer, int articleId, Discussion discussion, DiscussionWatch watch,
        bool includeComments, NewsDiscussionPostResult result = NewsDiscussionPostResult.None,
        Dictionary<int, NewsDiscussionComment[]>? pages = null,
        NewsDiscussionOpenResult openResult = NewsDiscussionOpenResult.None,
        Guid submissionId = default)
    {
        var count = discussion.Comments.Count;
        var page = Math.Min(watch.Page, Math.Max(0, count - 1) / NewsDiscussionLimits.PageSize);
        NewsDiscussionComment[]? comments = null;
        if (includeComments && (pages == null || !pages.TryGetValue(page, out comments)))
        {
            var end = count - page * NewsDiscussionLimits.PageSize;
            comments = new NewsDiscussionComment[Math.Min(end, NewsDiscussionLimits.PageSize)];
            for (var index = 0; index < comments.Length; index++)
                comments[index] = discussion.Comments[end - 1 - index];
            pages?.Add(page, comments);
        }

        _ui.ServerSendUiMessage(viewer.Device, viewer.Key,
            new NewsDiscussionUpdateMessage(articleId, page, count, discussion.Locked,
                (int[])discussion.Counts.Clone(), discussion.Reactions.GetValueOrDefault(watch.User), comments,
                watch.Cartridge == null && CanUse(viewer.Actor, viewer.Device), result, openResult, submissionId), viewer.Actor);
    }
}
