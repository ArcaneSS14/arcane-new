using Content.Client.Eui;
using Content.Shared._Arcane.Administration.Outfits;
using Content.Shared.Administration;
using Content.Shared.Eui;
using JetBrains.Annotations;

namespace Content.Arcane.Client.Administration.Outfits;

/// <summary>
/// Client endpoint for the server's SetOutfitEui, discovered by the existing EUI protocol.
/// </summary>
[UsedImplicitly]
public sealed class SetOutfitEui : BaseEui
{
    private bool _closeRequested;
    private readonly OutfitEditorWindow _window;

    public SetOutfitEui()
    {
        _window = new OutfitEditorWindow();
        _window.ApplyPreset += (preset, special, items, card, effects, drop, ignore) =>
            SendMessage(new OutfitEditorMessage.Preset(preset.ID, special, items, card, effects, drop, ignore));
        _window.ApplyCustom += (items, card, effects, drop) => SendMessage(new OutfitEditorMessage.Custom(items, card, effects, drop));
        _window.InspectPreset += (request, preset, ignore) => SendMessage(new OutfitEditorMessage.PreviewRequest(request, preset, ignore));
        _window.InspectCard += (request, pda, worn) => SendMessage(new OutfitEditorMessage.InspectCard(request, pda, worn));
        _window.OnClose += OnClosed;
    }

    private void OnClosed()
    {
        _closeRequested = true;
        SendMessage(new CloseEuiMessage());
    }

    public override void Closed()
    {
        base.Closed();
        _window.OnClose -= OnClosed;
        _window.Close();
    }

    public override void HandleState(EuiStateBase state)
    {
        if (_closeRequested)
            return;
        var outfitState = (SetOutfitEuiState) state;
        if (outfitState.Template == null)
            return;

        if (!_window.IsOpen)
            _window.OpenCentered();
        _window.SetTarget(outfitState);
    }

    public override void HandleMessage(EuiMessageBase msg)
    {
        base.HandleMessage(msg);
        if (_closeRequested)
            return;

        if (msg is OutfitEditorMessage.Rejected rejected)
            _window.ShowRejected(rejected.Partial, rejected.Error, rejected.CurrentCard);
        else if (msg is OutfitEditorMessage.PreviewData preview)
            _window.ShowPresetPreview(preview);
        else if (msg is OutfitEditorMessage.CardData card)
            _window.ShowPdaCardData(card.RequestId, card.Card);
    }
}
