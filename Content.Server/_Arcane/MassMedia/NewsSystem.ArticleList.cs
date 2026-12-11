using Content.Shared._Arcane.MassMedia;
using Content.Shared.CartridgeLoader;
using Content.Shared.CartridgeLoader.Cartridges;
using Content.Shared.MassMedia.Systems;

namespace Content.Server.MassMedia.Systems;

public sealed partial class NewsSystem
{
    private void RemoveReaderArticle(List<NewsArticle> articles, int index)
    {
        var selected = new List<(NewsReaderCartridgeComponent Reader, int ArticleId)>();
        var query = EntityQueryEnumerator<NewsReaderCartridgeComponent>();
        while (query.MoveNext(out var uid, out var reader))
        {
            if (TryGetArticles(uid, out var readerArticles) && ReferenceEquals(readerArticles, articles) &&
                (uint)reader.ArticleNumber < (uint)articles.Count)
                selected.Add((reader, EnsureDiscussionId(articles, reader.ArticleNumber).DiscussionId));
        }

        articles.RemoveAt(index);
        foreach (var (reader, articleId) in selected)
        {
            var surviving = articles.FindIndex(article => article.DiscussionId == articleId);
            if (surviving >= 0)
                reader.ArticleNumber = surviving;
        }
    }

    private NewsReaderArticleSummary[] GetReaderArticleSummaries(List<NewsArticle> articles)
    {
        var summaries = new NewsReaderArticleSummary[articles.Count];
        for (var index = 0; index < articles.Count; index++)
        {
            var article = EnsureDiscussionId(articles, index);
            summaries[index] = new(article.DiscussionId, article.Title, article.Author, article.ShareTime);
        }

        return summaries;
    }

    private void OnReaderArticleSelected(Entity<NewsReaderCartridgeComponent> ent, NewsReaderSelectArticleMessage message)
    {
        if (!TryGetEntity(message.LoaderUid, out var loaderUid) ||
            !TryComp<CartridgeLoaderComponent>(loaderUid, out var loader) ||
            loader.ActiveProgram != ent.Owner ||
            !TryComp<CartridgeComponent>(ent, out var cartridge) || cartridge.LoaderUid != loaderUid ||
            !_ui.IsUiOpen(loaderUid.Value, loader.UiKey, message.Actor) ||
            !TryGetArticles(ent, out var articles))
            return;

        var index = articles.FindIndex(article => article.DiscussionId == message.ArticleId);
        if (index < 0)
            return;

        ent.Comp.ArticleNumber = index;
        UpdateReaderUi(ent, loaderUid.Value);
    }
}
