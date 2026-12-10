using System.Globalization;
using System.Linq;
using Content.Shared.Chemistry.Reagent;
using Content.Shared._Arcane.Chemistry;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Arcane.Chemistry;

public sealed partial class NanoChemWindow
{
    private static readonly Color Amber = Color.FromHex("#F6BC76");
    private static readonly Color Muted = Color.FromHex("#BDB1A5");
    private static readonly StyleBoxFlat DarkCard = PanelStyle("#22242C", "#504032");
    private static readonly StyleBoxFlat HeadingCard = PanelStyle("#30271F", "#795639");

    private void UpdateFooter()
    {
        if (_activeTab == NanoChemTab.Calculator && _plan != null && _orders.Count > 0)
        {
            Status.Text = L(_plan.Incomplete.Count > 0
                ? Equipment.Enabled ? "equipment-incomplete" : "incomplete"
                : Equipment.Enabled ? "equipment-footer" : "calculator-footer");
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

        QueueWorkspaceSave();
        OrderRows.Children.Clear();
        StockRows.Children.Clear();
        var hasOrders = _orders.Count != 0;
        NoOrders.Visible = !hasOrders;
        NoStock.Visible = !hasOrders;
        ClearOrders.Disabled = !hasOrders;

        _plan = _solver.Calculate(_orders, _preferredRecipes, Equipment);
        _vesselPlans.Clear();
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
            var remove = new NanoChemIcons.IconButton("close", L("remove")) { MinWidth = 28 };
            remove.OnPressed += _ =>
            {
                _orders.RemoveAll(target => target.Id == id);
                UpdatePlan();
            };
            row.AddChild(remove);
            var card = Stack();
            card.AddChild(row);
            if (order.PlannedQuantity is { } planned)
            {
                if (_plan.Incomplete.Contains(id))
                    card.AddChild(Wrap(L("equipment-incomplete"), Amber));
                else if (planned != order.Target.Quantity)
                {
                    card.AddChild(Wrap(Loc.GetString("nanochem-equipment-expected",
                        ("requested", Quantity(order.Target.Quantity)), ("yield", Quantity(planned))), Amber));
                }
            }
            card.AddChild(Wrap(Loc.GetString("nanochem-batch-steps", ("count", order.Steps.Count)), Muted));
            if (EquipmentChoices(order) is { } choices)
                card.AddChild(choices);
            foreach (var step in order.Steps.Where(step => float.IsFinite(step.Recipe.MinTemperature) && step.Recipe.MinTemperature > 0))
            {
                card.AddChild(Method(Loc.GetString("nanochem-batch-heat",
                    ("name", ReagentName(step.Output.Id)), ("temp", step.Recipe.MinTemperature)),
                    glyph: "local_fire_department", accent: Amber));
            }
            OrderRows.AddChild(Backed(card, DarkCard));
        }

        foreach (var (id, amount) in _plan.Stock.OrderBy(pair => ReagentName(pair.Key), StringComparer.CurrentCultureIgnoreCase))
            StockRows.AddChild(ReagentLink(id, amount,
                _plan.Incomplete.Contains(id) ? "⚠ " : ""));

        if (_plan.Catalysts.Count > 0)
        {
            StockRows.AddChild(Section(Loc.GetString("nanochem-catalysts")));
            foreach (var (id, amount) in _plan.Catalysts.OrderBy(pair => ReagentName(pair.Key), StringComparer.CurrentCultureIgnoreCase))
                StockRows.AddChild(ReagentLink(id, amount));
        }
        UpdateFooter();
        if (_activeTab == NanoChemTab.Synthesis)
            RenderSynthesis();
        else
            _graphRevision++;
    }

    private readonly Dictionary<string, Dictionary<string, string>> _stageDependencies = new(StringComparer.Ordinal);
    private int _drawnGraphRevision = -1;
    private NanoChemPlanSolver.Order? _shownOrder;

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
        SwitchTab(NanoChemTab.Synthesis);
    }

    private void RenderSynthesis()
    {
        if (_drawnGraphRevision == _graphRevision)
            return;
        _drawnGraphRevision = _graphRevision;
        SynthesisHeader.Children.Clear();
        LabRouteSummary.Children.Clear();
        StageDetails.Children.Clear();
        _stages.Clear();
        _stageDependencies.Clear();
        _shownOrder = null;
        _graph.DiagramTitle = L("roadmap");
        var targetSelector = new OptionButton { HorizontalExpand = true, Filterable = true };
        SynthesisHeader.AddChild(new Label { Text = L("reagent-selector"), VerticalAlignment = VAlignment.Center });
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
            QueueWorkspaceSave();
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
            _graph.SetGraph(Array.Empty<NanoChemSynthesisGraph.Node>());
            return;
        }
        targetSelector.SelectId(targetIndex);
        var batchOrder = _plan?.Orders.FirstOrDefault(candidate => candidate.Target.Id == id);
        var displayPlan = batchOrder != null ? _plan
            : _solver.Calculate(new[] { new NanoChemPlanSolver.Amount(id, 100) }, _preferredRecipes, Equipment);
        _shownOrder = batchOrder ?? displayPlan?.Orders.FirstOrDefault();
        if (_shownOrder == null)
            return;

        if (Equipment.Enabled)
            BuildLabSummary(_shownOrder);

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
                alternatives.AddItem(Loc.GetString("nanochem-route-option", ("number", i + 1), ("method", methodName)), i);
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
            SynthesisHeader.AddChild(new Label { Text = L("route-selector"), VerticalAlignment = VAlignment.Center });
            SynthesisHeader.AddChild(alternatives);
        }

        if (Equipment.Enabled && displayPlan?.Incomplete.Contains(id) == true)
        {
            _graph.SetGraph(Array.Empty<NanoChemSynthesisGraph.Node>());
            StageDetails.AddChild(Section(ReagentName(id)));
            StageDetails.AddChild(Wrap(L("equipment-incomplete"), Amber));
            return;
        }

        var nodes = new List<NanoChemSynthesisGraph.Node>();
        var allStages = new List<NanoChemPlanSolver.Step>();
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
        for (var i = 0; i < allStages.Count; i++)
        {
            var step = allStages[i];
            var nodeId = "stage-" + i.ToString(CultureInfo.InvariantCulture);
            // Stock comes from the lab; it belongs on the recipe sheet, not in the technology roadmap.
            var prerequisites = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var input in step.Inputs)
            {
                if (step.InputSources is { } sources)
                {
                    if (sources.TryGetValue(input.Id, out var source))
                        prerequisites.TryAdd(input.Id, "stage-" + source.ToString(CultureInfo.InvariantCulture));
                }
                else if (providers.TryGetValue(input.Id, out var provider))
                    prerequisites.TryAdd(input.Id, provider);
            }

            var number = i + 1;
            var links = prerequisites.Values.Distinct().ToArray();
            nodes.Add(new NanoChemSynthesisGraph.Node(nodeId, ReagentName(step.Output.Id), ReagentColor(step.Output.Id),
                _beakerGlass, links, number, step.Output.Id == id));
            _stages.Add(nodeId, (step, number));
            _stageDependencies.Add(nodeId, prerequisites);
            foreach (var product in step.Products)
                providers[product.Id] = nodeId;
        }
        if (!providers.TryGetValue(id, out var selected))
        {
            selected = "stock-" + id;
            nodes.Add(new NanoChemSynthesisGraph.Node(selected, ReagentName(id), ReagentColor(id), _beakerGlass,
                Array.Empty<string>(), Product: true));
        }

        // Include only steps that contribute to this product, even when batches share intermediates.
        var visible = new HashSet<string>(StringComparer.Ordinal) { selected };
        for (var i = nodes.Count - 1; i >= 0; i--)
            if (visible.Contains(nodes[i].Id))
                visible.UnionWith(nodes[i].PrerequisiteIds);
        var roadmap = nodes.Where(node => visible.Contains(node.Id)).ToArray();
        var first = _restoredStage is { } saved && visible.Contains(saved) ? saved : roadmap[0].Id;
        _restoredStage = null;
        _graph.SetGraph(roadmap, first);
        OpenStage(first);
    }

    private void OpenStage(string node)
    {
        QueueWorkspaceSave();
        StageDetails.Children.Clear();
        if (_shownOrder == null)
            return;

        if (!_stages.TryGetValue(node, out var entry))
        {
            StageDetails.AddChild(Section(Loc.GetString("nanochem-stock")));
            if (node.StartsWith("stock-", StringComparison.Ordinal))
                StageDetails.AddChild(ReagentLink(node[6..]));
            StageDetails.AddChild(Wrap(Loc.GetString("nanochem-source-direct"), Muted));
            return;
        }

        var (step, number) = entry;
        var heading = new BoxContainer { Margin = new Thickness(7, 5), SeparationOverride = 7 };
        heading.AddChild(Beaker(step.Output.Id, 49));
        var identity = Stack();
        identity.HorizontalExpand = true;
        identity.VerticalAlignment = VAlignment.Center;
        identity.AddChild(new Label { Text = Loc.GetString("nanochem-stage", ("number", number)), FontColorOverride = Amber });
        identity.AddChild(Wrap(ReagentName(step.Output.Id)));
        identity.AddChild(new Label { Text = Quantity(step.Output.Quantity), FontColorOverride = Amber });
        heading.AddChild(identity);
        StageDetails.AddChild(Backed(heading, HeadingCard));

        var conditions = Stack(7);
        conditions.AddChild(new Label { Text = L("conditions"), FontColorOverride = Amber });
        foreach (var mixer in step.Recipe.Mixers.Length == 0 ? new[] { "DummyMix" } : step.Recipe.Mixers)
            AddMethod(conditions, mixer);
        AddTemperatures(conditions, step.Recipe.MinTemperature, step.Recipe.MaxTemperature);
        StageDetails.AddChild(Backed(conditions, DarkCard));
        AddBatchDetails(step, node);
        StageDetails.AddChild(Section(L(step.Batches == null ? "inputs" : "equipment-total-inputs")));
        foreach (var input in step.Inputs)
        {
            var row = new BoxContainer { SeparationOverride = 3 };
            var reagent = ReagentLink(input.Id, input.Amount, input.Catalyst ? Loc.GetString("nanochem-catalyst-prefix") : "");
            reagent.HorizontalExpand = true;
            row.AddChild(reagent);
            if (_stageDependencies.TryGetValue(node, out var links) && links.TryGetValue(input.Id, out var before)
                && _stages.TryGetValue(before, out var dependency))
            {
                var stage = new Button
                {
                    Text = dependency.Number.ToString(CultureInfo.CurrentCulture),
                    ToolTip = Loc.GetString("nanochem-open-stage", ("number", dependency.Number)),
                    MinWidth = 28,
                };
                stage.OnPressed += _ => _graph.GoToNode(before);
                row.AddChild(stage);
            }
            StageDetails.AddChild(row);
        }
        StageDetails.AddChild(Section(L(step.Batches == null ? "yield" : "equipment-total-yield")));
        foreach (var product in step.Products)
            StageDetails.AddChild(ReagentLink(product.Id, product.Quantity, product.Id == step.Output.Id ? "" : Loc.GetString("nanochem-byproduct-prefix")));
        if (_preferredRecipes.TryGetValue(_shownOrder.Target.Id, out var preferred) &&
            _shownOrder.Steps.LastOrDefault()?.Recipe.Id != preferred)
            StageDetails.AddChild(Wrap(L("route-unavailable"), Muted));
        StageScroll.SetScrollValue(default);
    }

    private static BoxContainer Method(string text, Texture? texture = null, string? glyph = null, Color? accent = null)
    {
        var icon = glyph != null ? NanoChemIcons.Glyph(glyph, 18, accent) : new TextureRect
        {
            Texture = texture,
            SetSize = new(18, 18),
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            MouseFilter = MouseFilterMode.Ignore,
        };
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
