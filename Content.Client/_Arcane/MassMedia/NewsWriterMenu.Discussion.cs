using System.Globalization;
using Content.Client._Arcane.MassMedia;
using Content.Client.Localizations;
using Content.Client.Stylesheets;
using Content.Shared._Arcane.MassMedia;
using Content.Shared.MassMedia.Systems;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.MassMedia.Ui;

public sealed partial class NewsWriterMenu
{
    private NewsDiscussionPanel? _openDiscussion;
    private BoxContainer? _discussionHost;
    private int _selectedDiscussion;
    private readonly DynamicLocalizationManager _newsLocalization = IoCManager.Resolve<DynamicLocalizationManager>();
    private readonly List<Button> _discussionButtons = new();

    internal event Action<NewsDiscussionRequest>? DiscussionRequested;
    internal int DiscussionIdForIndex(int index) => _articleIds.GetValueOrDefault(index);

    private readonly Dictionary<int, int> _articleIds = new();

    internal void UpdateDiscussion(NewsDiscussionUpdateMessage update)
    {
        _openDiscussion?.Apply(update);
    }

    private void ClearDiscussionCards(NewsArticle[] articles)
    {
        var surviving = Array.Exists(articles, article => article.DiscussionId == _selectedDiscussion);
        _openDiscussion?.Orphan();
        if (!surviving)
        {
            _openDiscussion?.Close();
            _openDiscussion?.Dispose();
            _openDiscussion = null;
            _selectedDiscussion = 0;
        }
        _discussionHost = null;
        _articleIds.Clear();
        _discussionButtons.Clear();
    }

    private void AddDiscussionButton(NewsArticleCard card, int articleId, int index)
    {
        _articleIds[index] = articleId;
        var button = new Button
        {
            Text = Loc.GetString("arcane-news-discussion"),
            HorizontalExpand = true,
            StyleClasses = { StyleClass.ButtonOpenRight }
        };

        NewsActionButtons.AddIcon(button, NewsActionButtons.Discuss);
        card.DeleteButton.MinWidth = NewsActionButtons.DeleteWidth;
        NewsActionButtons.AddIcon(card.DeleteButton, NewsActionButtons.Delete);
        card.Actions.AddChild(button);
        _discussionButtons.Add(button);
        button.SetPositionInParent(0);
        button.OnPressed += _ => ToggleDiscussion(card.DiscussionHost, articleId);
        if (_selectedDiscussion == articleId && _openDiscussion is { } panel)
        {
            _discussionHost = card.DiscussionHost;
            _discussionHost.AddChild(panel);
        }
    }

    private void ToggleDiscussion(BoxContainer host, int articleId)
    {
        var close = _selectedDiscussion == articleId;
        _openDiscussion?.Close();
        if (_openDiscussion is { } previous)
        {
            _discussionHost?.RemoveChild(previous);
            previous.Dispose();
        }

        _openDiscussion = null;
        _discussionHost = null;
        _selectedDiscussion = 0;
        if (!close)
            ShowDiscussion(host, articleId);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _newsLocalization.CultureChanged += RefreshDiscussionLabels;
        RefreshDiscussionLabels(CultureInfo.CurrentCulture, CultureInfo.CurrentCulture);
    }

    protected override void ExitedTree()
    {
        _newsLocalization.CultureChanged -= RefreshDiscussionLabels;
        base.ExitedTree();
    }

    private void RefreshDiscussionLabels(CultureInfo previous, CultureInfo current)
    {
        var title = Loc.GetString("arcane-news-discussion");
        foreach (var button in _discussionButtons)
            button.Text = title;
    }

    private void InitializeNewsActions() => NewsActionButtons.AddIcon(ButtonCreate, NewsActionButtons.Create);

    private void ShowDiscussion(BoxContainer host, int articleId)
    {
        var panel = new NewsDiscussionPanel { Margin = new Thickness(8, 0, 8, 8) };
        _openDiscussion = panel;
        _selectedDiscussion = articleId;
        _discussionHost = host;
        panel.Request += request => DiscussionRequested?.Invoke(request);
        host.AddChild(panel);
        panel.Open(articleId, true);
    }
}

public sealed partial class NewsArticleCard
{
    internal BoxContainer DiscussionHost => ArticleCardBody;
    internal BoxContainer Actions => ArticleActions;
}
