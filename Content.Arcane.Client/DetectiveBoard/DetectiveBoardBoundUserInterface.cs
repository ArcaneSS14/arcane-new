using Content.Arcane.Shared.DetectiveBoard;
using JetBrains.Annotations;

namespace Content.Arcane.Client.DetectiveBoard;

[UsedImplicitly]
public sealed class DetectiveBoardBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private DetectiveBoardWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<DetectiveBoardWindow>();
        _window.Command += SendMessage;
        SendMessage(new DetectiveBoardCommandMessage(DetectiveCommand.Sync));
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        if (_window == null)
            return;

        switch (message)
        {
            case DetectiveBoardSnapshot snapshot:
                _window.UpdateBoard(snapshot);
                break;
            case DetectiveEvidenceDetail detail:
                _window.ShowDetail(detail);
                break;
            case DetectivePhotoPreview preview:
                _window.SetPreview(preview);
                break;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _window?.ClearTextures();
        base.Dispose(disposing);
    }
}
