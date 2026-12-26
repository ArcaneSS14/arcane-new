using Robust.Shared.Serialization;

namespace Content.Shared._Arcane.MassMedia;

/// <summary>
/// Article metadata for the news inbox; article bodies still travel only for the selected article.
/// </summary>
[Serializable, NetSerializable]
public sealed record NewsReaderArticleSummary(int Id, string Title, string? Author, TimeSpan Time);
