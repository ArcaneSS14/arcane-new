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
        private bool _closeRequested; // Arcane
        private readonly OutfitEditorWindow _window; // Arcane-Edit: SetOutfitMenu > OutfitEditorWindow
        /* // Arcane-Edit-Start: The editor no longer resolves the entity manager here.
        private IEntityManager _entManager;
        */ // Arcane-Edit-End

        public SetOutfitEui()
        {
            /* // Arcane-Edit-Start: The editor no longer resolves the entity manager here.
            _entManager = IoCManager.Resolve<IEntityManager>();
            */ // Arcane-Edit-End
            _window = new OutfitEditorWindow(); // Arcane-Edit: new SetOutfitMenu() > new OutfitEditorWindow()
            // Arcane-Start
            _window.ApplyPreset += (preset, special, items, card, effects) => SendMessage(new OutfitEditorMessage.Preset(preset.ID, special, items, card, effects));
            _window.ApplyCustom += (items, card, effects) => SendMessage(new OutfitEditorMessage.Custom(items, card, effects));
            _window.InspectCard += (request, pda, worn) => SendMessage(new OutfitEditorMessage.InspectCard(request, pda, worn));
            // Arcane-End
            _window.OnClose += OnClosed;
        }

        private void OnClosed()
        {
            _closeRequested = true; // Arcane
            SendMessage(new CloseEuiMessage());
        }

        /* // Arcane-Edit-Start: The editor opens only after a valid target snapshot.
        public override void Opened()
        {
            _window.OpenCentered();
        }
        */ // Arcane-Edit-End

        public override void Closed()
        {
            base.Closed();
            _window.OnClose -= OnClosed; // Arcane
            _window.Close();
        }

        public override void HandleState(EuiStateBase state)
        {
            // Arcane-Start: Discard snapshots in flight when the editor closes locally.
            if (_closeRequested)
                return;
            // Arcane-End
            var outfitState = (SetOutfitEuiState) state;
            // Arcane-Edit-Start: Do not show an empty window if the target vanished during opening.
            if (outfitState.Template == null)
                return;

            if (!_window.IsOpen)
                _window.OpenCentered();
            _window.SetTarget(outfitState);
            // Arcane-Edit-End

        }
        // Arcane-Start
        public override void HandleMessage(EuiMessageBase msg)
        {
            base.HandleMessage(msg);
            if (_closeRequested)
                return;

            if (msg is OutfitEditorMessage.Rejected rejected)
                _window.ShowRejected(rejected.Partial, rejected.Error, rejected.CurrentCard);
            else if (msg is OutfitEditorMessage.CardData card)
                _window.ShowPdaCardData(card.RequestId, card.Card);
        }
        // Arcane-End
    }
}
