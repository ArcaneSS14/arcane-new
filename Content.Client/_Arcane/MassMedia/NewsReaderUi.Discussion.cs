using Content.Client._Arcane.MassMedia;
using Content.Client._Arcane.PDA;
using Content.Client.UserInterface.Motion;
using Content.Shared._Arcane.MassMedia;
using Content.Shared.CartridgeLoader;
using Content.Shared.CartridgeLoader.Cartridges;
using Robust.Client.UserInterface;

namespace Content.Client.CartridgeLoader.Cartridges;

public sealed partial class NewsReaderUi
{
    private BoundUserInterface? _discussionUi;
    private readonly HashSet<int> _readArticles = [];

    public override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is NewsDiscussionUpdateMessage update)
            _fragment?.Discussion.Apply(update);
    }

    private void AttachDiscussion(BoundUserInterface ui)
    {
        _discussionUi = ui;
        _fragment!.Discussion.Request += request => ui.SendMessage(new CartridgeUiMessage(new NewsReaderDiscussionMessage(request)));
        _fragment.OnArticleSelected += articleId => ui.SendMessage(new CartridgeUiMessage(new NewsReaderSelectArticleMessage(articleId)));
    }

    private bool PrepareArticleState(NewsReaderBoundUserInterfaceState state)
    {
        if (_fragment is not { } fragment)
            return false;

        fragment.UpdateArticleList(state.Articles, _readArticles, state.NotificationOn);
        if (fragment.SelectedArticleId == 0)
            return false;

        if (!Array.Exists(state.Articles, article => article.Id == fragment.SelectedArticleId))
        {
            fragment.ShowArticleList();
            return false;
        }

        if (state.Article.DiscussionId != fragment.SelectedArticleId)
            return false;

        _readArticles.Add(fragment.SelectedArticleId);
        fragment.UpdateArticleList(state.Articles, _readArticles, state.NotificationOn);
        fragment.ShowSelectedArticle();
        return true;
    }

    private void PrepareEmptyState(bool notificationOn)
    {
        _fragment?.UpdateArticleList([], _readArticles, notificationOn);
        _fragment?.ShowArticleList();
    }
}

public sealed partial class NewsReaderUiFragment : IPdaLayoutAware
{
    internal NewsDiscussionPanel Discussion { get; } = new() { Visible = false, Margin = new Thickness(8, 2, 8, 8) };
    internal int SelectedArticleId { get; private set; }
    internal event Action<int>? OnArticleSelected;
    private NewsReaderArticleSummary[] _articles = [];

    private void InitializeDiscussion()
    {
        AddStyleClass(UiMotionUIController.NoStaggerStyleClass);
        BackToArticles.OnPressed += _ => ShowArticleList();
        ArticleList.ArticleSelected += SelectArticle;
        ArticleList.NotificationToggled += () => OnNotificationSwithPressed?.Invoke();
        PageText.Orphan();
        PageTextContainer.AddChild(PageText);
        PageTextContainer.AddChild(Discussion);
    }

    internal void UpdateArticleList(NewsReaderArticleSummary[] articles, HashSet<int> readArticles, bool notificationOn)
    {
        _articles = articles;
        ArticleList.UpdateArticles(articles, readArticles, notificationOn);
    }

    public void SelectAdjacentArticle(int offset)
    {
        var index = Array.FindIndex(_articles, article => article.Id == SelectedArticleId);
        var target = index + offset;
        if (index < 0 || target < 0 || target >= _articles.Length)
            return;

        SelectArticle(_articles[target].Id);
    }

    public void SelectArticle(int articleId)
    {
        if (!Array.Exists(_articles, article => article.Id == articleId))
            return;

        SelectedArticleId = articleId;
        OnArticleSelected?.Invoke(articleId);
    }

    internal void ShowArticleList()
    {
        SelectedArticleId = 0;
        Discussion.Close();
        var changed = ReaderView.Visible;
        ReaderView.Visible = false;
        ArticleList.Visible = true;
        if (changed)
            UserInterfaceManager.GetUIController<UiMotionUIController>().AnimatePanel(ArticleList);
    }

    internal void ShowSelectedArticle()
    {
        var changed = !ReaderView.Visible;
        ArticleList.Visible = false;
        ReaderView.Visible = true;
        if (changed)
            UserInterfaceManager.GetUIController<UiMotionUIController>().AnimatePanel(ReaderView);
    }

    /// <inheritdoc />
    public void ApplyPdaLayout(bool landscape, float width)
    {
        var columns = landscape && width >= 580f;
        Control host = columns ? DiscussionScroll : PageTextContainer;
        if (Discussion.Parent == host)
            return;

        Discussion.Orphan();
        host.AddChild(Discussion);
        DiscussionScroll.Visible = columns;
        Discussion.Margin = columns ? new Thickness(0) : new Thickness(8, 8, 8, 8);
        PageTextScroll.SizeFlagsStretchRatio = columns ? 1.15f : 1f;
    }
}
