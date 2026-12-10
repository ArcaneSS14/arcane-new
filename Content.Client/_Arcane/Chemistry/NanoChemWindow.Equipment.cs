using System.Globalization;
using System.Linq;
using Robust.Client.UserInterface;
using Content.Shared._Arcane.Chemistry;
using Robust.Shared.Graphics.RSI;
using Content.Shared.Chemistry.Components;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.Chemistry;

public sealed partial class NanoChemWindow
{
    private readonly List<Vessel> _vessels = [];
    private readonly Dictionary<int, NanoChemPlanSolver.Plan> _vesselPlans = [];
    private HashSet<string> _dispenserStock = new(StringComparer.Ordinal);

    private sealed record Vessel(EntProtoId Prototype, string Label, decimal Capacity, bool MachineSlot, decimal MaxPour);
    private Vessel? SelectedVessel => VesselSelector.SelectedId > 0 ? _vessels[VesselSelector.SelectedId - 1] : null;
    private NanoChemPlanSolver.Equipment Equipment => EquipmentFor(SelectedVessel);
    private NanoChemPlanSolver.Equipment EquipmentFor(Vessel? vessel) => new(
        DispenserMode.Pressed || ChemMasterMode.Pressed || vessel != null,
        vessel?.Capacity, DispenserMode.Pressed, ChemMasterMode.Pressed, _terminalSettings,
        vessel is { MachineSlot: false },
        vessel?.MaxPour ?? _vessels.FirstOrDefault(candidate => candidate.Prototype.Id == "LargeBeaker")?.MaxPour);

    private void InitializeEquipment()
    {
        VesselSelector.AddItem(L("equipment-unlimited"), 0);
        foreach (var (id, label) in new[]
        {
            ("Beaker", "equipment-beaker"), ("LargeBeaker", "equipment-large-beaker"),
            ("Jug", "equipment-jug"), ("BluespaceBeaker", "equipment-bluespace"),
        })
        {
            if (!_prototypes.TryIndex(new EntProtoId(id), out var vessel)
                || !vessel.TryComp(out SolutionComponent? solution, _factory)
                || solution.Solution.MaxVolume <= 0)
                continue;

            var capacity = (decimal) solution.Solution.MaxVolume.Double();
            var machineSlot = vessel.TryComp(out FitsInDispenserComponent? _, _factory);
            var maxPour = vessel.TryComp(out SolutionTransferComponent? transfer, _factory)
                ? (decimal) transfer.MaximumTransferAmount.Double() : capacity;
            _vessels.Add(new Vessel(new EntProtoId(id), label, capacity, machineSlot, maxPour));
            VesselSelector.AddItem(Loc.GetString("nanochem-equipment-vessel-option",
                ("name", L(label)), ("capacity", Quantity(capacity))), _vessels.Count);
        }

        VesselSelector.SelectId(0);
        VesselSelector.OnItemSelected += args =>
        {
            SelectVessel(args.Id);
        };
        DispenserMode.OnToggled += _ => UpdatePlan();
        ChemMasterMode.OnToggled += _ => UpdatePlan();
    }

    private void SelectVessel(int id)
    {
        VesselSelector.SelectId(id);
        UpdatePlan();
    }

    private Control? EquipmentChoices(NanoChemPlanSolver.Order order)
    {
        if (_solver == null || !Equipment.UsesMachines || SelectedVessel is not { } current)
            return null;

        var baseActions = _solver.EstimateActions(order, Equipment);
        var baseBatches = CountBatches(order);
        var options = new List<(Vessel Vessel, int Id, NanoChemPlanSolver.Order Order, long Actions, int Batches)>();
        for (var index = 0; index < _vessels.Count; index++)
        {
            var vessel = _vessels[index];
            if (vessel.Capacity <= current.Capacity)
                continue;
            var equipment = EquipmentFor(vessel);
            if (!_vesselPlans.TryGetValue(index, out var proposed))
            {
                proposed = _solver.Calculate(_orders, _preferredRecipes, equipment);
                _vesselPlans.Add(index, proposed);
            }
            if (proposed.Incomplete.Contains(order.Target.Id) ||
                proposed.Orders.FirstOrDefault(candidate => candidate.Target.Id == order.Target.Id) is not { } alternative)
                continue;
            var actions = _solver.EstimateActions(alternative, equipment);
            var batches = CountBatches(alternative);
            if (baseBatches == 0 || actions < baseActions || actions == baseActions && batches < baseBatches)
                options.Add((vessel, index + 1, alternative, actions, batches));
        }

        if (options.Count == 0)
            return null;
        var best = options.OrderBy(option => option.Actions).ThenBy(option => option.Batches)
            .ThenBy(option => option.Vessel.Capacity).First();

        var choices = Stack(4);
        choices.AddChild(Wrap(L("equipment-compare"), Amber));
        choices.AddChild(Wrap(Describe(current, order, baseActions, baseBatches)));
        var alternativeCard = Clickable(Wrap(Describe(best.Vessel, best.Order, best.Actions, best.Batches)), () => SelectVessel(best.Id));
        alternativeCard.ToolTip = L("equipment-choose-plan");
        choices.AddChild(alternativeCard);
        return Backed(choices, DarkCard);

        static int CountBatches(NanoChemPlanSolver.Order entry) =>
            entry.Steps.Sum(stage => stage.Batches?.Sum(batch => batch.Repeat) ?? 0);
        static string Describe(Vessel vessel, NanoChemPlanSolver.Order entry, long clicks, int portions) =>
            portions == 0 ? Loc.GetString("nanochem-equipment-unavailable-vessel", ("vessel", L(vessel.Label)))
                : Loc.GetString("nanochem-equipment-plan-choice", ("vessel", L(vessel.Label)),
                    ("amount", Quantity(entry.PlannedQuantity ?? entry.Target.Quantity)), ("clicks", clicks), ("batches", portions));
    }

    private void AddBatchDetails(NanoChemPlanSolver.Step step, string node)
    {
        if (step.Batches is not { Length: > 0 } batches)
            return;

        StageDetails.AddChild(Section(L("equipment-batches")));
        bool Intermediate(string id) => _stageDependencies.TryGetValue(node, out var links) && links.ContainsKey(id);
        bool Dispensable(string id) => DispenserMode.Pressed && !Intermediate(id) && _dispenserStock.Contains(id);
        var incompatible = Equipment.IncompatibleSlot && Equipment.UsesMachines;
        foreach (var batch in batches)
        {
            var panel = Stack(7);
            panel.AddChild(Wrap(Loc.GetString("nanochem-equipment-batch",
                ("count", batch.Repeat), ("yield", Quantity(batch.Output)), ("peak", Quantity(batch.Peak))), Amber));

            var trigger = batch.Inputs.Length > 1
                ? batch.Inputs.Where(input => !input.Catalyst && (Dispensable(input.Id) ||
                    Intermediate(input.Id) && ChemMasterMode.Pressed))
                    .OrderByDescending(input => !incompatible && NanoChemDoses.IsSingle(input.Amount, Intermediate(input.Id)))
                    .ThenByDescending(input => input.Amount)
                    .FirstOrDefault().Id
                : null;
            var stagedTrigger = trigger != null && !incompatible &&
                !NanoChemDoses.IsSingle(batch.Inputs.First(input => input.Id == trigger).Amount, Intermediate(trigger));
            var needsSecond = incompatible || stagedTrigger || !ChemMasterMode.Pressed && batch.Inputs.Any(input => Intermediate(input.Id));
            if (needsSecond)
                panel.AddChild(Wrap(L(_terminalSettings.SecondVessel ? "equipment-two" : "equipment-two-warning"), Amber));

            foreach (var input in batch.Inputs.OrderBy(input => input.Id == trigger))
            {
                var prefix = input.Catalyst ? L("catalyst-prefix") : string.Empty;
                panel.AddChild(ReagentLink(input.Id, input.Amount, prefix));
                var buffer = Intermediate(input.Id) && ChemMasterMode.Pressed;
                var fromMachine = Dispensable(input.Id) || buffer;
                if (fromMachine)
                {
                    var doses = NanoChemDoses.Split(input.Amount, buffer);
                    var directLast = trigger == input.Id && !incompatible && !stagedTrigger;
                    panel.AddChild(Wrap(Loc.GetString(directLast ? "nanochem-equipment-dose-last" :
                        buffer ? "nanochem-equipment-buffer-dose" : "nanochem-equipment-dose",
                        ("buttons", FormatDoses(doses))), Muted));
                }
                else if (Intermediate(input.Id))
                {
                    panel.AddChild(Wrap(Loc.GetString("nanochem-equipment-measure-previous", ("amount", Quantity(input.Amount))), Muted));
                }

                if (fromMachine && (incompatible || stagedTrigger && input.Id == trigger) ||
                    Intermediate(input.Id) && !buffer)
                {
                    var source = fromMachine ? L("equipment-measuring-vessel") : L("equipment-previous-vessel");
                    panel.AddChild(TransferCard(input.Amount, source, input.Id == trigger));
                }
            }

            foreach (var product in batch.Products.Where(product => product.Id != step.Output.Id))
                panel.AddChild(ReagentLink(product.Id, product.Quantity, L("byproduct-prefix")));
            if (step.Recipe.Products.Length > 1)
                panel.AddChild(Wrap(L(ChemMasterMode.Pressed ? "equipment-isolate-buffer" : "equipment-isolate"), Amber));

            StageDetails.AddChild(Backed(panel, DarkCard));
        }

        if (step.Used is { } used && used < step.Output.Quantity)
        {
            StageDetails.AddChild(Wrap(Loc.GetString(ChemMasterMode.Pressed ? "nanochem-equipment-spare-buffer" :
                "nanochem-equipment-spare-discard", ("used", Quantity(used)), ("left", Quantity(step.Output.Quantity - used))), Amber));
        }
        StageDetails.AddChild(Wrap(L("equipment-clean"), Muted));
        if (incompatible)
            StageDetails.AddChild(Wrap(L("equipment-slot"), Muted));
    }

    private Control TransferCard(decimal amount, string source, bool last)
    {
        var row = new BoxContainer { Margin = new Thickness(5, 3), SeparationOverride = 4 };
        row.AddChild(VesselIcon(new EntProtoId("LargeBeaker")));
        row.AddChild(NanoChemIcons.Glyph("chevron_right", 15));
        row.AddChild(VesselIcon(SelectedVessel?.Prototype ?? new EntProtoId("LargeBeaker")));
        row.AddChild(Wrap(Loc.GetString(last ? "nanochem-equipment-pour-last" : "nanochem-equipment-pour",
            ("amount", Quantity(amount)), ("source", source)), Amber));
        return Backed(row, HeadingCard);

        TextureRect VesselIcon(EntProtoId id) => new()
        {
            SetSize = new(18, 18), Stretch = TextureRect.StretchMode.KeepAspectCentered,
            VerticalAlignment = VAlignment.Center,
            Texture = _entities.System<Robust.Client.GameObjects.SpriteSystem>().GetPrototypeIcon(id).GetFrame(RsiDirection.South, 0),
        };
    }

    private void BuildLabSummary(NanoChemPlanSolver.Order order)
    {
        if (order.Steps.Count == 0)
            return;

        var card = Stack(5);
        var vessel = SelectedVessel is { } selected ? L(selected.Label) : L("equipment-unlimited");
        var actions = Equipment.UsesMachines && _solver != null ? _solver.EstimateActions(order, Equipment) : 0;
        var title = actions > 0
            ? Loc.GetString("nanochem-equipment-workbench-actions", ("vessel", vessel), ("actions", actions))
            : Loc.GetString("nanochem-equipment-workbench", ("vessel", vessel));
        card.AddChild(Wrap(title, Amber));
        var sources = order.Steps.SelectMany(step => step.Inputs.Where(input =>
            step.InputSources?.ContainsKey(input.Id) == true)).GroupBy(input => input.Id).ToArray();
        if (ChemMasterMode.Pressed && sources.Length > 0)
        {
            var names = string.Join(" · ", sources.Take(4).Select(group => ReagentName(group.Key) + " " +
                Quantity(group.Where(input => !input.Catalyst).Sum(input => input.Amount) +
                    group.Where(input => input.Catalyst).Select(input => input.Amount).DefaultIfEmpty().Max())));
            card.AddChild(Wrap(Loc.GetString("nanochem-equipment-buffer-summary", ("materials", names)), Muted));
            if (sources.Length > 4)
            {
                var full = new Button { Text = L("equipment-buffer-overview") };
                full.OnPressed += _ =>
                {
                    StageDetails.Children.Clear();
                    StageDetails.AddChild(Section(L("equipment-buffer-overview")));
                    StageDetails.AddChild(Wrap(L("equipment-buffer-overview-hint"), Muted));
                    foreach (var group in sources)
                        StageDetails.AddChild(ReagentLink(group.Key, group.Where(input => !input.Catalyst).Sum(input => input.Amount) +
                            group.Where(input => input.Catalyst).Select(input => input.Amount).DefaultIfEmpty().Max()));
                };
                card.AddChild(full);
            }
        }
        else if (sources.Length > 0 || Equipment.IncompatibleSlot && Equipment.UsesMachines)
            card.AddChild(Wrap(L(_terminalSettings.SecondVessel ? "equipment-two" : "equipment-two-warning"), Amber));
        LabRouteSummary.AddChild(Backed(card, HeadingCard));
    }

    private static string FormatDoses((int Button, int Repeat)[] doses) => string.Join(" + ", doses.Select(dose =>
        dose.Repeat == 1
            ? dose.Button.ToString(CultureInfo.CurrentCulture)
            : Loc.GetString("nanochem-equipment-clicks", ("count", dose.Repeat), ("dose", dose.Button))));
}
