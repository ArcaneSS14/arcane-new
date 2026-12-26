using Content.Shared.CartridgeLoader;
using Content.Shared.IdentityManagement;
using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.MassMedia;

/// <summary>
/// Wire limits for a station news discussion. Article bodies travel through the original news UI state.
/// </summary>
public static class NewsDiscussionLimits
{
    public const int CommentLength = 256;
    public const int CommentsPerArticle = 50;
    public const int PageSize = 8;
    public const int ReactionCount = 5;
}

[Serializable, NetSerializable]
public enum NewsDiscussionAction : byte
{
    Open,
    Close,
    Post,
    SetReaction,
    SetLocked,
    DeleteComment
}

[Serializable, NetSerializable]
public enum NewsDiscussionPostResult : byte
{
    None,
    Posted,
    Unavailable,
    RateLimited
}

[Serializable, NetSerializable]
public enum NewsDiscussionOpenResult : byte
{
    None,
    Loaded,
    RateLimited
}

[Serializable, NetSerializable]
public sealed record NewsDiscussionComment(int Id, string Author, string Text, TimeSpan Time,
    IdentityNameSnapshot? AuthorIdentity = null);

[Serializable, NetSerializable]
public sealed record NewsDiscussionRequest(
    int ArticleId,
    NewsDiscussionAction Action,
    int Value = 0,
    bool Enabled = false,
    string? Text = null,
    Guid SubmissionId = default);

[Serializable, NetSerializable]
public sealed class NewsReaderDiscussionMessage(NewsDiscussionRequest request) : CartridgeMessageEvent
{
    public readonly NewsDiscussionRequest Request = request;
}

/// <summary>
/// Requests an existing station article by its stable identity.
/// </summary>
[Serializable, NetSerializable]
public sealed class NewsReaderSelectArticleMessage(int articleId) : CartridgeMessageEvent
{
    public readonly int ArticleId = articleId;
}

[Serializable, NetSerializable]
public sealed class NewsWriterDiscussionMessage(NewsDiscussionRequest request) : BoundUserInterfaceMessage
{
    public readonly NewsDiscussionRequest Request = request;
}

[Serializable, NetSerializable]
public sealed class NewsDiscussionUpdateMessage(
    int articleId,
    int page,
    int commentCount,
    bool locked,
    int[] counts,
    byte selected,
    NewsDiscussionComment[]? comments,
    bool canModerate,
    NewsDiscussionPostResult postResult = NewsDiscussionPostResult.None,
    NewsDiscussionOpenResult openResult = NewsDiscussionOpenResult.None,
    Guid submissionId = default) : BoundUserInterfaceMessage
{
    public readonly int ArticleId = articleId;
    public readonly int Page = page;
    public readonly int CommentCount = commentCount;
    public readonly bool Locked = locked;
    public readonly int[] Counts = counts;
    public readonly byte Selected = selected;
    public readonly NewsDiscussionComment[]? Comments = comments;
    public readonly bool CanModerate = canModerate;
    public readonly NewsDiscussionPostResult PostResult = postResult;
    public readonly NewsDiscussionOpenResult OpenResult = openResult;
    public readonly Guid SubmissionId = submissionId;
}
