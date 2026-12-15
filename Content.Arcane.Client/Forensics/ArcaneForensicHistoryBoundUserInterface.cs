using Content.Arcane.Shared.Forensics;
using JetBrains.Annotations;
using Robust.Shared.Timing;
using CancellationTokenSource = System.Threading.CancellationTokenSource;

namespace Content.Arcane.Client.Forensics;

[UsedImplicitly]
public sealed class ArcaneForensicHistoryBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ArcaneForensicHistoryWindow? _window;
    private CancellationTokenSource? _initialSync;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<ArcaneForensicHistoryWindow>();
        _window.Command += SendMessage;
        _window.OnClose += StopSync;
        _initialSync = new CancellationTokenSource();
        Timer.SpawnRepeating(500, RequestInitialHistory, _initialSync.Token);
        RequestInitialHistory();
    }

    private void RequestInitialHistory()
        => SendMessage(new ForensicHistoryCommand(ForensicHistoryAction.Select));

    private void StopSync()
    {
        _initialSync?.Cancel();
        _initialSync?.Dispose();
        _initialSync = null;
    }

    protected override void ReceiveMessage(BoundUserInterfaceMessage message)
    {
        if (message is ForensicHistoryView history)
        {
            StopSync();
            _window?.UpdateHistory(history);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _window != null)
        {
            StopSync();
            _window.Command -= SendMessage;
            _window.OnClose -= StopSync;
            _window = null;
        }
        base.Dispose(disposing);
    }
}
