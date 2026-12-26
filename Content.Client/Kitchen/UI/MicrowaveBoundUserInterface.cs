// using Content.Shared.Chemistry.Reagent; // Arcane-Edit: ReagentQuantity import > Removed
using Content.Shared.Kitchen.Components;
using JetBrains.Annotations;
// Arcane-Edit-Start: These imports were only used by the removed ingredient list.
// using Robust.Client.GameObjects;
// using Robust.Client.Graphics;
// Arcane-Edit-End
using Robust.Client.UserInterface;
// using Robust.Client.UserInterface.Controls; // Arcane-Edit: ItemList import > Removed

namespace Content.Client.Kitchen.UI
{
    [UsedImplicitly]
    public sealed class MicrowaveBoundUserInterface : BoundUserInterface
    {
        [ViewVariables]
        private MicrowaveMenu? _menu;

        /* // Arcane-Edit-Start: Ingredient rows now carry their own entity IDs.
        [ViewVariables]
        private readonly Dictionary<int, EntityUid> _solids = new();

        [ViewVariables]
        private readonly Dictionary<int, ReagentQuantity> _reagents = new();
        */ // Arcane-Edit-End

        public MicrowaveBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
        {
        }

        protected override void Open()
        {
            base.Open();
            _menu = this.CreateWindow<MicrowaveMenu>();
            _menu.StartButton.OnPressed += _ => SendPredictedMessage(new MicrowaveStartCookMessage());
            _menu.EjectButton.OnPressed += _ => SendPredictedMessage(new MicrowaveEjectMessage());
            // Arcane-Edit-Start: Use entity-based ingredient buttons and send the selected preset.
            _menu.OnIngredientPressed += ingredient =>
            {
                if (!EntMan.Deleted(ingredient))
                    SendPredictedMessage(new MicrowaveEjectSolidIndexedMessage(EntMan.GetNetEntity(ingredient)));
            };
            _menu.OnCookTimeSelected += (index, seconds) =>
                SendPredictedMessage(new MicrowaveSelectCookTimeMessage(index, seconds));
            // Arcane-Edit-End
        }

        protected override void UpdateState(BoundUserInterfaceState state)
        {
            base.UpdateState(state);
            // Arcane-Edit-Start: Pass the replicated state to the display.
            if (state is MicrowaveUpdateUserInterfaceState current && _menu != null)
                _menu.RefreshDisplay(EntMan.GetEntityArray(current.ContainedSolids), current);
            // Arcane-Edit-End
        }

        /* // Arcane-Edit-Start: The display now builds its ingredient sprites.
        private void RefreshContentsDisplay(EntityUid[] containedSolids)
        {
            _reagents.Clear();

            if (_menu == null) return;

            _solids.Clear();
            _menu.IngredientsList.Clear();
            foreach (var entity in containedSolids)
            {
                if (EntMan.Deleted(entity))
                {
                    return;
                }

                // TODO just use sprite view

                Texture? texture;
                if (EntMan.TryGetComponent<IconComponent>(entity, out var iconComponent))
                {
                    texture = EntMan.System<SpriteSystem>().GetIcon(iconComponent);
                }
                else if (EntMan.TryGetComponent<SpriteComponent>(entity, out var spriteComponent))
                {
                    texture = spriteComponent.Icon?.Default;
                }
                else
                {
                    continue;
                }

                var solidItem = _menu.IngredientsList.AddItem(EntMan.GetComponent<MetaDataComponent>(entity).EntityName, texture);
                var solidIndex = _menu.IngredientsList.IndexOf(solidItem);
                _solids.Add(solidIndex, entity);
            }
        }
        */ // Arcane-Edit-End
    }
}
