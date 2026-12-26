using Content.Arcane.Shared.ReadyManifest;
using Content.Client.Eui;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Arcane.Client.ReadyManifest;

/// <summary>
/// Displays the server's offer and sends back only the recipient's decision.
/// </summary>
[UsedImplicitly]
public sealed class RoundstartJobOfferEui : BaseEui
{
    private readonly RoundstartJobOfferWindow _window = new();
    private bool _serverClosed;

    public RoundstartJobOfferEui()
    {
        _window.Answered += accept => SendMessage(new RoundstartJobOfferDecision(accept));
        _window.OnClose += () =>
        {
            if (!_serverClosed)
                SendMessage(new CloseEuiMessage());
        };
    }

    public override void Opened() => _window.OpenCentered();

    public override void Closed()
    {
        _serverClosed = true;
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (state is RoundstartJobOfferState offer)
            _window.ShowOffer(offer);
    }
}
