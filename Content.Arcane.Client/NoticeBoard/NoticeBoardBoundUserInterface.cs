using Content.Arcane.Shared.NoticeBoard;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.NoticeBoard;

[UsedImplicitly]
public sealed class NoticeBoardBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private NoticeBoardWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<NoticeBoardWindow>();
        _window.ReadRequested += item => SendMessage(new NoticeBoardReadMessage(item));
        _window.TakeRequested += item => SendMessage(new NoticeBoardTakeMessage(item));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is NoticeBoardState board)
            _window?.SetEntries(board.Entries);
    }
}
