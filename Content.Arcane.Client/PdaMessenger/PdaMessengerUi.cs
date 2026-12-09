using Content.Arcane.Shared.PdaMessenger;
using Content.Client.UserInterface.Fragments;
using Content.Shared.CartridgeLoader;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.PdaMessenger;

/// <summary>
/// Client cartridge UI fragment controller for Arcane PDA Messenger.
/// </summary>
[UsedImplicitly]
public sealed partial class PdaMessengerUi : UIFragment
{
    private PdaMessengerUiFragment? _fragment;

    /// <inheritdoc />
    public override Control GetUIFragmentRoot()
    {
        return _fragment!;
    }

    /// <inheritdoc />
    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _fragment = new PdaMessengerUiFragment();
        _fragment.OnSend += (recipientId, text) =>
            Send(userInterface, new PdaMessengerSendMessage(recipientId, text));
        _fragment.OnOpenConversation += conversationId =>
            Send(userInterface, new PdaMessengerOpenConversation(conversationId));
    }

    /// <inheritdoc />
    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is PdaMessengerUiState messengerState)
            _fragment?.UpdateState(messengerState);
    }

    private static void Send(BoundUserInterface userInterface, IPdaMessengerUiMessagePayload payload)
    {
        userInterface.SendMessage(new CartridgeUiMessage(new PdaMessengerUiMessageEvent(payload)));
    }
}
