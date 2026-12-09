using Content.Client._Arcane.MassMedia;
using Content.Shared._Arcane.MassMedia;
using Content.Shared.CartridgeLoader;
using Robust.Client.UserInterface;

namespace Content.Client.CartridgeLoader.Cartridges;

public sealed partial class NewsReaderUi
{
    private BoundUserInterface? _discussionUi;

    private void AttachDiscussion(BoundUserInterface ui)
    {
        _discussionUi = ui;
        _fragment!.Discussion.Request += request => ui.SendMessage(new CartridgeUiMessage(new NewsReaderDiscussionMessage(request)));
    }
}

public sealed partial class NewsReaderUiFragment
{
    internal NewsDiscussionPanel Discussion { get; } = new() { Visible = false, Margin = new Thickness(8, 2, 8, 8) };

    private void InitializeDiscussion()
    {
        PageText.Orphan();
        PageTextContainer.AddChild(PageText);
        PageTextContainer.AddChild(Discussion);
    }
}
