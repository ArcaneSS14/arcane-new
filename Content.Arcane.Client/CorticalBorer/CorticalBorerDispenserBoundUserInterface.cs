// SPDX-FileCopyrightText: 2025 Coenx-flex
//
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using Content.Arcane.Shared.CorticalBorer;
using Content.Client.UserInterface.Controls;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Arcane.Client.CorticalBorer
{
    [UsedImplicitly]
    public sealed class CorticalBorerDispenserBoundUserInterface : BoundUserInterface
    {
        private CorticalBorerDispenserWindow? _window;

        public CorticalBorerDispenserBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {

        }

        protected override void Open()
        {
            base.Open();

            _window = this.CreateWindow<CorticalBorerDispenserWindow>();
            _window.SetInfoFromEntity(EntMan, Owner);

            _window.AmountGrid.OnButtonPressed += text =>
            {
                if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                    SendMessage(new CorticalBorerDispenserSetInjectAmountMessage(amount));
            };

            _window.OnDispenseReagentButtonPressed += id => SendMessage(new CorticalBorerDispenserInjectMessage(id));
        }

        /// <inheritdoc/>
        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);

            var castState = (CorticalBorerDispenserBoundUserInterfaceState) state;
            _window?.UpdateState(castState);
        }
    }
}
