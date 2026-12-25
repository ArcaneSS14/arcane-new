using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.EntitySystems;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.UserInterface.Systems.Atmos.GasTank
{
    [UsedImplicitly]
    public sealed class GasTankBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private GasTankWindow? _window;

        public GasTankBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        public void SetOutputPressure(float value)
        {
            SendPredictedMessage(new GasTankSetPressureMessage
            {
                Pressure = value
            });
        }

        public void ToggleInternals()
        {
            SendPredictedMessage(new GasTankToggleInternalsMessage());
        }

        protected override void Open()
        {
            base.Open();
            _window = this.CreateWindow<GasTankWindow>();
            _window.Entity = Owner;
            _window.SetTitle(EntMan.GetComponent<MetaDataComponent>(Owner).EntityName);
            _window.OnOutputPressure += SetOutputPressure;
            _window.OnToggleInternals += ToggleInternals;
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            // Arcane-Edit-Start: Component refresh also supports discarding rejected input.
            RefreshControls();
            // Arcane-Edit-End

            if (state is GasTankBoundUserInterfaceState cast)
                _window?.UpdateState(cast);
        }

        // Arcane-Start
        /// <summary>
        /// Refreshes controls from the component, optionally discarding a rejected pressure edit.
        /// </summary>
        public void RefreshControls(bool forcePressure = false)
        {
            if (!EntMan.TryGetComponent(Owner, out GasTankComponent? component))
                return;

            var canConnect = EntMan.System<SharedGasTankSystem>().CanConnectToInternals((Owner, component));
            _window?.Update(canConnect, component.IsConnected, component.ReleasePressure, forcePressure);
        }
        // Arcane-End

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            _window?.Close();
        }
    }
}
