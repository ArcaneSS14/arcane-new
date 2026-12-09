using System.Globalization;
using System.Linq;
using Content.Shared.Chemistry.Reagent;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Chemistry;

public sealed partial class ChemCalculatorWindow
{
    private static readonly Color Amber = Color.FromHex("#F6BC76");
    private static readonly Color Muted = Color.FromHex("#BDB1A5");
    private static readonly StyleBoxFlat DarkCard = PanelStyle("#22242C", "#504032");
    private static readonly StyleBoxFlat HeadingCard = PanelStyle("#30271F", "#795639");

    private void UpdateFooter()
    {
        if (_activeTab == TerminalTab.Calculator && _plan != null && _orders.Count > 0)
        {
            Status.Text = Loc.GetString(_plan.Incomplete.Count > 0 ? "chem-calc-incomplete" : "chem-calc-footer");
            Status.ToolTip = _plan.Incomplete.Count == 0 ? null
                : string.Join(", ", _plan.Incomplete.Select(ReagentName).Order(StringComparer.CurrentCultureIgnoreCase));
            return;
        }
        Status.Text = L("footer");
        Status.ToolTip = null;
    }

    private void UpdatePlan()
    {
        if (_solver == null)
            return;

        OrderRows.Children.Clear();
        StockRows.Children.Clear();
        var hasOrders = _orders.Count != 0;
        NoOrders.Visible = !hasOrders;
        NoStock.Visible = !hasOrders;
        ClearOrders.Disabled = !hasOrders;

        _plan = _solver.Calculate(_orders, _preferredRecipes);
        foreach (var order in _plan.Orders)
        {
            var id = order.Target.Id;
            var row = new BoxContainer { Margin = new Thickness(5, 3), SeparationOverride = 3 };
            var identity = new BoxContainer { HorizontalExpand = true, SeparationOverride = 4 };
            identity.AddChild(Beaker(id, 28));
            identity.AddChild(new Label { Text = ReagentName(id), ClipText = true, HorizontalExpand = true, VerticalAlignment = VAlignment.Center });
            identity.AddChild(new Label { Text = Quantity(order.Target.Quantity), VerticalAlignment = VAlignment.Center, FontColorOverride = Amber });
            var details = Clickable(identity, () => OpenSynthesis(id), 2);
            details.ToolTip = L("to-synthesis");
            details.HorizontalExpand = true;
            row.AddChild(details);
            var remove = new Button { Text = "×", MinWidth = 28, ToolTip = Loc.GetString("chem-calc-remove") };
            remove.OnPressed += _ =>
            {
                _orders.RemoveAll(target => target.Id == id);
                UpdatePlan();
            };
            row.AddChild(remove);
            var card = Stack();
            card.AddChild(row);
            card.AddChild(Wrap(Loc.GetString("chem-terminal-batch-steps", ("count", order.Steps.Count)), Muted));
            foreach (var step in order.Steps.Where(step => float.IsFinite(step.Recipe.MinTemperature) && step.Recipe.MinTemperature > 0))
            {
                card.AddChild(Method(Loc.GetString("chem-terminal-batch-heat",
                    ("name", ReagentName(step.Output.Id)), ("temp", step.Recipe.MinTemperature)),
                    texturePath: "/Textures/Interface/VerbIcons/burn.svg.192dpi.png", accent: Amber));
            }
            OrderRows.AddChild(Backed(card, DarkCard));
        }

        foreach (var (id, amount) in _plan.Stock.OrderBy(pair => ReagentName(pair.Key), StringComparer.CurrentCultureIgnoreCase))
            StockRows.AddChild(ReagentLink(id, amount,
                _plan.Incomplete.Contains(id) ? "⚠ " : ""));

        if (_plan.Catalysts.Count > 0)
        {
            StockRows.AddChild(Section(Loc.GetString("chem-calc-catalysts")));
            foreach (var (id, amount) in _plan.Catalysts.OrderBy(pair => ReagentName(pair.Key), StringComparer.CurrentCultureIgnoreCase))
                StockRows.AddChild(ReagentLink(id, amount));
        }
        UpdateFooter();
        if (_activeTab == TerminalTab.Synthesis)
            RenderSynthesis();
        else
            _graphRevision++;
    }

    private int _drawnGraphRevision = -1;
    private ChemPlanSolver.Order? _shownOrder;

    private void OpenSynthesis(string id, string? preferred = null)
    {
        if (!_allowedReagents.Contains(id))
            return;
        var changed = _synthesisReagent != id;
        _synthesisReagent = id;
        if (preferred != null && _preferredRecipes.GetValueOrDefault(id) != preferred)
        {
            _preferredRecipes[id] = preferred;
            UpdatePlan();
            changed = true;
        }
        if (changed)
            _graphRevision++;
        SwitchTab(TerminalTab.Synthesis);
    }

    private void RenderSynthesis()
    {
        if (_drawnGraphRevision == _graphRevision)
            return;
        _drawnGraphRevision = _graphRevision;
        SynthesisHeader.Children.Clear();
        StageDetails.Children.Clear();
        _stages.Clear();
        _shownOrder = null;
        var targetSelector = new OptionButton { HorizontalExpand = true, Filterable = true };
        SynthesisHeader.AddChild(targetSelector);
        var targets = _catalog.Select(candidate => candidate.Id).ToArray();
        targetSelector.AddItem(L("select-target"), -1);
        targetSelector.SetItemDisabled(0, true);
        for (var i = 0; i < targets.Length; i++)
            targetSelector.AddItem(ReagentName(targets[i]), i);
        targetSelector.OnItemSelected += args =>
        {
            if (args.Id < 0 || args.Id >= targets.Length)
                return;
            _synthesisReagent = targets[args.Id];
            _graphRevision++;
            RenderSynthesis();
        };
        var id = _synthesisReagent;
        var targetIndex = id == null ? -1 : Array.IndexOf(targets, id);
        if (id == null || targetIndex < 0 || _solver == null)
        {
            targetSelector.SelectId(-1);
            targetSelector.Disabled = targets.Length == 0;
            StageDetails.AddChild(Section(L("synthesis")));
            StageDetails.AddChild(Wrap(L("select-target"), Muted));
            _graph.SetGraph(Array.Empty<ChemSynthesisGraph.Node>());
            return;
        }
        targetSelector.SelectId(targetIndex);
        var batchOrder = _plan?.Orders.FirstOrDefault(candidate => candidate.Target.Id == id);
        _shownOrder = batchOrder;
        if (_shownOrder == null)
            _shownOrder = _solver.Calculate(new[] { new ChemPlanSolver.Amount(id, 100) }, _preferredRecipes).Orders.FirstOrDefault();
        if (_shownOrder == null)
            return;

        if (_production.TryGetValue(id, out var reactions) && reactions.Length > 1)
        {
            var alternatives = new OptionButton { HorizontalExpand = true };
            alternatives.AddItem(L("auto-route"), -2);
            for (var i = 0; i < reactions.Length; i++)
            {
                var route = reactions[i];
                var method = route.MixingCategories?.FirstOrDefault().Id ?? "DummyMix";
                var methodName = _prototypes.TryIndex<Content.Shared.Chemistry.Reaction.MixingCategoryPrototype>(method, out var category)
                    ? Loc.GetString(category.VerbText) : L("production");
                alternatives.AddItem(Loc.GetString("chem-terminal-route-option", ("number", i + 1), ("method", methodName)), i);
            }
            var choice = _preferredRecipes.TryGetValue(id, out var recipe)
                ? Array.FindIndex(reactions, candidate => candidate.ID == recipe)
                : -1;
            alternatives.SelectId(choice >= 0 ? choice : -2);
            alternatives.OnItemSelected += args =>
            {
                if (args.Id >= 0 && args.Id < reactions.Length)
                    _preferredRecipes[id] = reactions[args.Id].ID;
                else
                    _preferredRecipes.Remove(id);
                _graphRevision++;
                UpdatePlan();
            };
            SynthesisHeader.AddChild(alternatives);
        }

        var nodes = new List<ChemSynthesisGraph.Node>();
        var allStages = new List<ChemPlanSolver.Step>();
        if (batchOrder != null && _plan != null)
        {
            foreach (var order in _plan.Orders)
            {
                allStages.AddRange(order.Steps);
                if (order.Target.Id == id)
                    break;
            }
        }
        else
            allStages.AddRange(_shownOrder.Steps);

        var providers = new Dictionary<string, string>(StringComparer.Ordinal);
        var sourceNodes = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < allStages.Count; i++)
        {
            var step = allStages[i];
            var nodeId = "stage-" + i.ToString(CultureInfo.InvariantCulture);
            var prerequisites = new List<string>();
            foreach (var input in step.Inputs)
            {
                if (providers.TryGetValue(input.Id, out var provider))
                {
                    if (!prerequisites.Contains(provider))
                        prerequisites.Add(provider);
                    continue;
                }

                var source = "stock-" + input.Id;
                if (sourceNodes.Add(source))
                    nodes.Add(new ChemSynthesisGraph.Node(source, ReagentName(input.Id), ReagentColor(input.Id),
                        _beakerGlass, Array.Empty<string>()));
                if (!prerequisites.Contains(source))
                    prerequisites.Add(source);
            }
            var number = i + 1;
            nodes.Add(new ChemSynthesisGraph.Node(nodeId, ReagentName(step.Output.Id), ReagentColor(step.Output.Id), _beakerGlass, prerequisites, number));
            _stages.Add(nodeId, (step, number));
            foreach (var product in step.Products)
                providers[product.Id] = nodeId;
        }
        if (!providers.TryGetValue(id, out var selected))
        {
            selected = "stock-" + id;
            if (sourceNodes.Add(selected))
                nodes.Add(new ChemSynthesisGraph.Node(selected, ReagentName(id), ReagentColor(id), _beakerGlass, Array.Empty<string>()));
        }
        // Keep only the ancestors of the selected product, including preparations shared by earlier batches.
        var visible = new HashSet<string>(StringComparer.Ordinal) { selected };
        for (var i = nodes.Count - 1; i >= 0; i--)
            if (visible.Contains(nodes[i].Id))
                visible.UnionWith(nodes[i].PrerequisiteIds);
        _graph.SetGraph(nodes.Where(node => visible.Contains(node.Id)).ToArray(), selected);
        OpenStage(selected);
    }

    private void OpenStage(string node)
    {
        StageDetails.Children.Clear();
        if (_shownOrder == null)
            return;

        if (!_stages.TryGetValue(node, out var entry))
        {
            StageDetails.AddChild(Section(Loc.GetString("chem-calc-stock")));
            if (node.StartsWith("stock-", StringComparison.Ordinal))
                StageDetails.AddChild(ReagentLink(node[6..]));
            StageDetails.AddChild(Wrap(Loc.GetString("chem-calc-source-direct"), Muted));
            return;
        }

        var (step, number) = entry;
        var card = Stack(7);
        StageDetails.AddChild(Section(Loc.GetString("chem-terminal-stage", ("number", number))));
        card.AddChild(ReagentLink(step.Output.Id, step.Output.Quantity));
        foreach (var mixer in step.Recipe.Mixers.Length == 0 ? new[] { "DummyMix" } : step.Recipe.Mixers)
            AddMethod(card, mixer);
        AddTemperatures(card, step.Recipe.MinTemperature, step.Recipe.MaxTemperature);
        card.AddChild(new Label { Text = L("inputs"), FontColorOverride = Amber });
        foreach (var input in step.Inputs)
            card.AddChild(ReagentLink(input.Id, input.Amount, input.Catalyst ? Loc.GetString("chem-calc-catalyst-prefix") : ""));
        card.AddChild(new Label { Text = L("yield"), FontColorOverride = Amber });
        foreach (var product in step.Products)
            card.AddChild(ReagentLink(product.Id, product.Quantity, product.Id == step.Output.Id ? "" : Loc.GetString("chem-calc-byproduct-prefix")));
        StageDetails.AddChild(Backed(card, DarkCard));
        if (_preferredRecipes.TryGetValue(_shownOrder.Target.Id, out var preferred) &&
            _shownOrder.Steps.LastOrDefault()?.Recipe.Id != preferred)
            StageDetails.AddChild(Wrap(L("route-unavailable"), Muted));
        StageScroll.SetScrollValue(default);
    }

    private static BoxContainer Method(string text, Texture? texture = null, string? texturePath = null, Color? accent = null)
    {
        var icon = new TextureRect
        {
            Texture = texture,
            SetSize = new(18, 18),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MouseFilter = MouseFilterMode.Ignore,
        };
        if (texturePath != null)
            icon.TexturePath = texturePath;
        return new BoxContainer
        {
            SeparationOverride = 5,
            Margin = new Thickness(4, 0, 0, 1),
            Children = { icon, Wrap(text, accent) },
        };
    }

    private static PanelContainer Backed(Control child, StyleBox box) => new()
    {
        PanelOverride = box,
        Children = { child },
    };
}
