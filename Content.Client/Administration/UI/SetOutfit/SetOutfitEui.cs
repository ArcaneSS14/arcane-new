using Content.Client.Eui;
using Content.Shared.Administration;
using Content.Shared.Eui;
using JetBrains.Annotations;
// Arcane-Start
using Content.Client._Arcane.Administration.Outfits;
using Content.Shared._Arcane.Administration.Outfits;
// Arcane-End

namespace Content.Client.Administration.UI.SetOutfit
{
    [UsedImplicitly]
    public sealed class SetOutfitEui : BaseEui
    {
        // Arcane-Edit-Start: Bind the Arcane editor without replacing the EUI identifier
        private readonly OutfitEditorWindow _window;
        // Arcane-Edit-End

        public SetOutfitEui()
        {
            // Arcane-Edit-Start
            _window = new OutfitEditorWindow();
            // Arcane-Edit-End
            // Arcane-Start
            _window.ApplyPreset += (preset, special, items, card, effects) => SendMessage(new OutfitEditorMessage.Preset(preset.ID, special, items, card, effects));
            _window.ApplyCustom += (items, card, effects) => SendMessage(new OutfitEditorMessage.Custom(items, card, effects));
            _window.InspectCard += (request, pda, worn) => SendMessage(new OutfitEditorMessage.InspectCard(request, pda, worn));
            // Arcane-End
            _window.OnClose += OnClosed;
        }

        private void OnClosed()
        {
            SendMessage(new CloseEuiMessage());
        }

        public override void Opened()
        {
            _window.OpenCentered();
        }

        public override void Closed()
        {
            base.Closed();
            _window.OnClose -= OnClosed; // Arcane
            _window.Close();
        }

        public override void HandleState(EuiStateBase state)
        {
            var outfitState = (SetOutfitEuiState) state;
            _window.SetTarget(outfitState); // Arcane-Edit: target ID > editor state

        }
        // Arcane-Start
        public override void HandleMessage(EuiMessageBase msg)
        {
            base.HandleMessage(msg);
            if (msg is OutfitEditorMessage.Rejected rejected)
                _window.ShowRejected(rejected.Partial);
            else if (msg is OutfitEditorMessage.CardData card)
                _window.ShowPdaCardData(card.RequestId, card.Card);
        }
        // Arcane-End
    }
}
