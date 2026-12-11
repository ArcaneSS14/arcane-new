using Content.Client.UserInterface.Fragments;
using Content.Shared.CartridgeLoader.Cartridges;
using Content.Shared.CartridgeLoader;
using Robust.Client.UserInterface;

namespace Content.Client.CartridgeLoader.Cartridges;

public sealed partial class NewsReaderUi : UIFragment
{
    private NewsReaderUiFragment? _fragment;

    public override Control GetUIFragmentRoot()
    {
        return _fragment!;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        // Arcane-Start: a loader state refresh must not replace an already attached news fragment
        if (_fragment is { Disposed: false } && ReferenceEquals(_discussionUi, userInterface))
            return;
        // Arcane-End

        _fragment = new NewsReaderUiFragment();
        AttachDiscussion(userInterface); // Arcane

        _fragment.OnNextButtonPressed += () =>
        {
            _fragment.SelectAdjacentArticle(1); // Arcane-Edit: Next action > select the adjacent article by stable ID
        };
        _fragment.OnPrevButtonPressed += () =>
        {
            _fragment.SelectAdjacentArticle(-1); // Arcane-Edit: Prev action > select the adjacent article by stable ID
        };
        _fragment.OnNotificationSwithPressed += () =>
        {
            SendNewsReaderMessage(NewsReaderUiAction.NotificationSwitch, userInterface);
        };
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        switch (state)
        {
            case NewsReaderBoundUserInterfaceState cast:
                // Arcane-Start: leave the inbox visible until a selected article arrives
                if (!PrepareArticleState(cast))
                    break;
                // Arcane-End
                _fragment?.UpdateState(cast.Article, cast.TargetNum, cast.TotalNum, cast.NotificationOn);
                // Arcane-Start
                if (_fragment is { } fragment && fragment.Discussion.ArticleId != cast.Article.DiscussionId)
                    fragment.Discussion.Open(cast.Article.DiscussionId, false);
                // Arcane-End
                break;
            case NewsReaderEmptyBoundUserInterfaceState empty:
                PrepareEmptyState(empty.NotificationOn); // Arcane
                _fragment?.UpdateEmptyState(empty.NotificationOn);
                _fragment?.Discussion.Close(); // Arcane
                break;
        }
    }

    private void SendNewsReaderMessage(NewsReaderUiAction action, BoundUserInterface userInterface)
    {
        var newsMessage = new NewsReaderUiMessageEvent(action);
        var message = new CartridgeUiMessage(newsMessage);
        userInterface.SendMessage(message);
    }
}
