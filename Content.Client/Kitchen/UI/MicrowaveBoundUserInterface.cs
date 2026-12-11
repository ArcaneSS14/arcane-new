using Content.Shared.Kitchen.Components;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.Kitchen.UI
{
    [UsedImplicitly]
    public sealed class MicrowaveBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private MicrowaveMenu? _menu;

        // Arcane-Edit-Start: Keep the existing server state and messages, with entity-based ingredient buttons.
        public MicrowaveBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();
            _menu = this.CreateWindow<MicrowaveMenu>();
            _menu.StartButton.OnPressed += _ => SendPredictedMessage(new MicrowaveStartCookMessage());
            _menu.EjectButton.OnPressed += _ => SendPredictedMessage(new MicrowaveEjectMessage());
            _menu.OnIngredientPressed += ingredient =>
            {
                if (!EntMan.Deleted(ingredient))
                    SendPredictedMessage(new MicrowaveEjectSolidIndexedMessage(EntMan.GetNetEntity(ingredient)));
            };
            _menu.OnCookTimeSelected += (index, seconds) =>
                SendPredictedMessage(new MicrowaveSelectCookTimeMessage(index, seconds));
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);
            if (state is MicrowaveUpdateUserInterfaceState current && _menu != null)
                _menu.RefreshDisplay(EntMan.GetEntityArray(current.ContainedSolids), current);
        }
        // Arcane-Edit-End
    }
}
