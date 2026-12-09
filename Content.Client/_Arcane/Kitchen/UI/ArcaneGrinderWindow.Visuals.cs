using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared.Chemistry.Reagent;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Kitchen.UI;

public sealed partial class ArcaneGrinderWindow
{
    private static readonly Vector2 SlotSize = new(66, 66);
    private static readonly StyleBoxFlat EmptySlot = new() { BackgroundColor = Color.FromHex("#262833") };
    private static readonly StyleBoxFlat EvenRow = new() { BackgroundColor = Color.FromHex("#1B1B1E") };
    private static readonly StyleBoxFlat OddRow = new() { BackgroundColor = Color.FromHex("#202025") };

    private static PanelContainer CreateEmptySlot() => new()
    {
        PanelOverride = EmptySlot,
        MinSize = SlotSize,
        MouseFilter = MouseFilterMode.Ignore,
    };

    private Button CreateIngredient(EntityUid entity, string name)
    {
        var button = new Button
        {
            MinSize = SlotSize,
            RectClipContent = true,
            StyleClasses = { StyleClass.ButtonOpenBoth },
            ToolTip = name,
        };

        if (_entities.HasComponent<SpriteComponent>(entity))
        {
            var sprite = new SpriteView
            {
                Scale = new Vector2(1.25f),
                MouseFilter = MouseFilterMode.Ignore,
            };
            sprite.SetEntity(entity);
            button.AddChild(sprite);
        }
        else if (_entities.TryGetComponent<IconComponent>(entity, out var icon))
        {
            button.AddChild(new TextureRect
            {
                Texture = _entities.System<SpriteSystem>().GetIcon(icon),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
                MouseFilter = MouseFilterMode.Ignore,
            });
        }
        else
        {
            button.Text = name;
            button.ClipText = true;
        }

        return button;
    }

    private static PanelContainer CreateReagentRow(ReagentQuantity reagent, ReagentPrototype? prototype, int index)
    {
        var name = prototype?.LocalizedName ?? Loc.GetString("arcane-grinder-unknown-reagent");
        return new PanelContainer
        {
            PanelOverride = index % 2 == 0 ? EvenRow : OddRow,
            Children =
            {
                new BoxContainer
                {
                    Margin = new Thickness(5, 3),
                    SeparationOverride = 6,
                    Children =
                    {
                        new Label { Text = name, ToolTip = name, ClipText = true, HorizontalExpand = true },
                        new Label
                        {
                            Text = Loc.GetString("arcane-grinder-quantity", ("quantity", reagent.Quantity)),
                            StyleClasses = { StyleClass.LabelWeak },
                        },
                        new PanelContainer
                        {
                            MinWidth = 4,
                            PanelOverride = new StyleBoxFlat { BackgroundColor = prototype?.SubstanceColor ?? Color.White },
                        },
                    },
                },
            },
        };
    }
}
