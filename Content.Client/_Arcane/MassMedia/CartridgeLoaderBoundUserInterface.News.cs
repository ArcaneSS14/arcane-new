using Content.Client.CartridgeLoader.Cartridges;
using Content.Shared._Arcane.MassMedia;

namespace Content.Client.CartridgeLoader;

public abstract partial class CartridgeLoaderBoundUserInterface
{
    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        base.ReceiveMessage(message);
        if (message is NewsDiscussionUpdateMessage discussion &&
            _activeCartridgeUI is NewsReaderUi &&
            _activeUiFragment is NewsReaderUiFragment fragment)
            fragment.Discussion.Apply(discussion);
    }
}
