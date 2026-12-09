using System.Linq;
using Content.Client.Stylesheets;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Chemistry;

public sealed partial class ChemCalculatorWindow
{
    private static readonly Color Amber = Color.FromHex("#F6BC76");
    private static readonly Color Teal = Color.FromHex("#8FD1C5");
    private static readonly StyleBoxFlat DarkRow = new() { BackgroundColor = Color.FromHex("#262C38") };
    private static readonly StyleBoxFlat DarkCard = new()
    {
        BackgroundColor = Color.FromHex("#1F2734"),
        BorderColor = Color.FromHex("#39465B"),
        BorderThickness = new Thickness(1),
    };

    private void UpdatePlan()
    {
        OrderRows.Children.Clear();
        StockRows.Children.Clear();
        StepRows.Children.Clear();
        var hasOrders = _orders.Count != 0;
        NoOrders.Visible = !hasOrders;
        NoStock.Visible = !hasOrders;
        NoSteps.Visible = !hasOrders;
        ClearOrders.Disabled = !hasOrders;

        var plan = _solver.Calculate(_orders);
        foreach (var order in _orders)
        {
            var id = order.Id;
            var row = ReagentRow(id, order.Quantity);
            var remove = new Button
            {
                Text = "×",
                MinWidth = 24,
                ToolTip = Loc.GetString("chem-calc-remove"),
            };
            remove.OnPressed += _ =>
            {
                _orders.RemoveAll(target => target.Id == id);
                UpdatePlan();
            };
            row.AddChild(remove);
            OrderRows.AddChild(Backed(row, DarkRow));
        }

        foreach (var (id, amount) in plan.Stock.OrderBy(pair => ReagentName(pair.Key), StringComparer.CurrentCultureIgnoreCase))
            StockRows.AddChild(Backed(ReagentRow(id, amount), DarkRow));

        if (plan.Catalysts.Count > 0)
        {
            StockRows.AddChild(new Label
            {
                Margin = new Thickness(2, 8, 0, 0),
                Text = Loc.GetString("chem-calc-catalysts"),
                FontColorOverride = Amber,
            });
            foreach (var (id, amount) in plan.Catalysts.OrderBy(pair => ReagentName(pair.Key), StringComparer.CurrentCultureIgnoreCase))
                StockRows.AddChild(Backed(ReagentRow(id, amount), DarkRow));
        }

        foreach (var order in plan.Orders)
            AddOrderSteps(order);

        Status.Text = Loc.GetString(plan.Incomplete.Count > 0 ? "chem-calc-incomplete" : "chem-calc-footer");
        Status.ToolTip = plan.Incomplete.Count == 0 ? null
            : string.Join(", ", plan.Incomplete.Select(ReagentName).Order(StringComparer.CurrentCultureIgnoreCase));
    }

    private void AddOrderSteps(ChemPlanSolver.Order order)
    {
        var title = ReagentRow(order.Target.Id, order.Target.Quantity);
        title.Modulate = Teal;
        StepRows.AddChild(Backed(title, DarkRow));
        if (order.Steps.Count == 0)
        {
            StepRows.AddChild(new Label
            {
                Text = Loc.GetString("chem-calc-source-direct"),
                StyleClasses = { StyleClass.LabelWeak },
                Margin = new Thickness(8, 4),
            });
            return;
        }

        for (var i = 0; i < order.Steps.Count; i++)
            StepRows.AddChild(CreateStep(order.Steps[i], i + 1));
    }

    private PanelContainer CreateStep(ChemPlanSolver.Step step, int number)
    {
        var list = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(8, 5), SeparationOverride = 2 };
        var header = ReagentRow(step.Output.Id, step.Output.Quantity, $"{number:00}  ");
        header.Modulate = Teal;
        list.AddChild(header);

        var methods = step.Recipe.Mixers.Length == 0 ? ["DummyMix"] : step.Recipe.Mixers;
        foreach (var id in methods)
        {
            if (_prototypes.TryIndex<MixingCategoryPrototype>(id, out var mixer))
                list.AddChild(Method(Loc.GetString(mixer.VerbText), _entities.System<SpriteSystem>().Frame0(mixer.Icon)));
        }

        if (step.Recipe.MinTemperature > 0)
            list.AddChild(Method(Loc.GetString("chem-calc-min-temp", ("temp", step.Recipe.MinTemperature)),
                texturePath: "/Textures/Interface/Alerts/temperature.rsi/hot1.png", accent: Amber));

        if (float.IsFinite(step.Recipe.MaxTemperature))
            list.AddChild(Method(Loc.GetString("chem-calc-max-temp", ("temp", step.Recipe.MaxTemperature)),
                texturePath: "/Textures/Interface/Alerts/temperature.rsi/cold1.png", accent: Teal));

        foreach (var input in step.Inputs)
        {
            var prefix = input.Catalyst ? Loc.GetString("chem-calc-catalyst-prefix") : string.Empty;
            list.AddChild(ReagentRow(input.Id, input.Amount, prefix, compact: true));
        }

        foreach (var product in step.Products.Where(product => product.Id != step.Output.Id))
            list.AddChild(ReagentRow(product.Id, product.Quantity, Loc.GetString("chem-calc-byproduct-prefix"), compact: true));

        return Backed(list, DarkCard);
    }

    private BoxContainer ReagentRow(string id, decimal amount, string prefix = "", bool compact = false)
    {
        var name = ReagentName(id);
        var color = _prototypes.TryIndex<ReagentPrototype>(id, out var prototype) ? prototype.SubstanceColor : Color.White;
        return new BoxContainer
        {
            Margin = compact ? new Thickness(10, 0, 3, 0) : new Thickness(5, 3),
            SeparationOverride = 5,
            Children =
            {
                new PanelContainer
                {
                    MinWidth = 3,
                    Margin = new Thickness(0, 3),
                    PanelOverride = new StyleBoxFlat { BackgroundColor = color },
                },
                new Label { Text = prefix + name, ToolTip = name, ClipText = true, HorizontalExpand = true, VerticalAlignment = VAlignment.Center },
                new Label { Text = Quantity(amount), VerticalAlignment = VAlignment.Center },
            },
        };
    }

    private static BoxContainer Method(string text, Texture? texture = null, string? texturePath = null, Color? accent = null)
    {
        var icon = new TextureRect
        {
            Texture = texture,
            SetSize = new(15, 15),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MouseFilter = MouseFilterMode.Ignore,
        };
        if (texturePath != null)
            icon.TexturePath = texturePath;

        return new BoxContainer
        {
            SeparationOverride = 5,
            Margin = new Thickness(4, 0, 0, 1),
            Children =
            {
                icon,
                new Label { Text = text, FontColorOverride = accent, ClipText = true, HorizontalExpand = true },
            },
        };
    }

    private static PanelContainer Backed(Control child, StyleBox box) => new()
    {
        PanelOverride = box,
        Children = { child },
    };
}
