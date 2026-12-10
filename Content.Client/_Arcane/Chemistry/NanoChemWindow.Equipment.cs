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
        }

        RefreshEquipmentLabels(0);
        VesselSelector.OnItemSelected += args =>
        {
            SelectVessel(args.Id);
        };
        DispenserMode.OnToggled += _ => EquipmentChanged();
        ChemMasterMode.OnToggled += _ => EquipmentChanged();
    }

    private void SelectVessel(int id)
    {
        VesselSelector.SelectId(id);
        EquipmentChanged();
    }

    private void EquipmentChanged()
    {
        if (_applyingWorkspace)
            return;

        UpdatePlan();
        SaveWorkspaceNow();
    }

    private void RefreshEquipmentLabels(int selected)
    {
        VesselSelector.Clear();
        VesselSelector.AddItem(L("equipment-unlimited"), 0);
        for (var i = 0; i < _vessels.Count; i++)
        {
            var vessel = _vessels[i];
            VesselSelector.AddItem(Loc.GetString("nanochem-equipment-vessel-option",
                ("name", L(vessel.Label)), ("capacity", Quantity(vessel.Capacity))), i + 1);
        }

        VesselSelector.SelectId(selected);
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

    private void AddBatchDetails(NanoChemPlanSolver.Step step)
    {
        if (step.Batches is not { Length: > 0 } batches)
            return;

        StageDetails.AddChild(Section(L("equipment-batches")));
        var incompatible = Equipment.IncompatibleSlot && Equipment.UsesMachines;
        foreach (var batch in batches)
        {
            var panel = Stack(7);
            panel.AddChild(Wrap(Loc.GetString("nanochem-equipment-batch",
                ("count", batch.Repeat), ("yield", Quantity(batch.Output)), ("peak", Quantity(batch.Peak))), Amber));

            var portions = batch.Inputs.Select(input =>
            {
                var produced = batch.InputSources?.GetValueOrDefault(input.Id)
                    ?.Where(source => source.StepIndex.HasValue).Sum(source => source.Quantity) ?? 0;
                return (Input: input, Produced: produced, External: input.Amount - produced,
                    Dispenser: DispenserMode.Pressed && _dispenserStock.Contains(input.Id));
            }).ToArray();

            bool HasMachineDose(decimal produced, decimal external, bool dispenser)
                => produced > 0 && ChemMasterMode.Pressed || external > 0 && dispenser;
            bool IsSingleDose(decimal produced, decimal external, bool dispenser)
                => produced > 0 && external == 0 && ChemMasterMode.Pressed && NanoChemDoses.IsSingle(produced, true)
                   || external > 0 && produced == 0 && dispenser && NanoChemDoses.IsSingle(external, false);

            var trigger = portions.Length > 1
                ? portions.Where(part => !part.Input.Catalyst && HasMachineDose(part.Produced, part.External, part.Dispenser))
                    .OrderByDescending(part => IsSingleDose(part.Produced, part.External, part.Dispenser))
                    .ThenByDescending(part => part.Input.Amount).FirstOrDefault()
                : default;
            var triggerId = trigger.Input.Id;
            var stagedTrigger = triggerId != null &&
                (incompatible || !IsSingleDose(trigger.Produced, trigger.External, trigger.Dispenser));
            var needsSecond = incompatible || stagedTrigger ||
                              !ChemMasterMode.Pressed && portions.Any(part => part.Produced > 0);
            if (needsSecond)
                panel.AddChild(Wrap(L(_terminalSettings.SecondVessel ? "equipment-two" : "equipment-two-warning"), Amber));

            foreach (var part in portions.OrderBy(part => part.Input.Id == triggerId))
            {
                var (input, produced, external, dispenser) = part;
                var prefix = input.Catalyst ? L("catalyst-prefix") : string.Empty;
                panel.AddChild(ReagentLink(input.Id, input.Amount, prefix));

                var isTrigger = triggerId == input.Id;
                var stageWholeInput = isTrigger && stagedTrigger;
                if (external > 0)
                    AddPortion(external, dispenser, false, false);
                if (produced > 0)
                {
                    if (ChemMasterMode.Pressed)
                        AddPortion(produced, true, true, true);
                    else if (batch.InputSources?.GetValueOrDefault(input.Id) is { } sources)
                        foreach (var source in sources.Where(source => source.StepIndex.HasValue))
                            AddPortion(source.Quantity, false, false, true);
                }

                if (stageWholeInput)
                    panel.AddChild(TransferCard(input.Amount, L("equipment-measuring-vessel"), true));

                void AddPortion(decimal amount, bool machine, bool buffer, bool intermediate)
                {
                    if (machine)
                    {
                        var doses = NanoChemDoses.Split(amount, buffer);
                        var key = isTrigger && !stagedTrigger ? buffer ? "equipment-buffer-dose-last" : "equipment-dose-last" :
                            buffer ? "equipment-buffer-dose" : "equipment-dose";
                        panel.AddChild(Wrap(Loc.GetString("nanochem-" + key, ("buttons", FormatDoses(doses))), Muted));
                    }
                    else
                    {
                        var key = intermediate ? "equipment-measure-previous" : "equipment-measure-stock";
                        panel.AddChild(Wrap(Loc.GetString("nanochem-" + key, ("amount", Quantity(amount))), Muted));
                    }

                    if (!stageWholeInput && (machine && incompatible || intermediate && !buffer))
                    {
                        var source = machine ? L("equipment-measuring-vessel") : L("equipment-previous-vessel");
                        panel.AddChild(TransferCard(amount, source, false));
                    }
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
        var sources = order.Steps.SelectMany(step => step.Inputs.Select(input =>
            (input.Id, input.Catalyst, Quantity: step.InputSources?.GetValueOrDefault(input.Id)
                ?.Where(source => source.StepIndex.HasValue).Sum(source => source.Quantity) ?? 0)))
            .Where(item => item.Quantity > 0).GroupBy(item => item.Id)
            .Select(group => (Id: group.Key, Quantity: group.Where(input => !input.Catalyst).Sum(input => input.Quantity) +
                group.Where(input => input.Catalyst).Select(input => input.Quantity).DefaultIfEmpty().Max())).ToArray();
        if (ChemMasterMode.Pressed && sources.Length > 0)
        {
            var names = string.Join(" · ", sources.Take(4).Select(source => ReagentName(source.Id) + " " + Quantity(source.Quantity)));
            card.AddChild(Wrap(Loc.GetString("nanochem-equipment-buffer-summary", ("materials", names)), Muted));
            if (sources.Length > 4)
            {
                var full = new Button { Text = L("equipment-buffer-overview") };
                full.OnPressed += _ =>
                {
                    StageDetails.Children.Clear();
                    StageDetails.AddChild(Section(L("equipment-buffer-overview")));
                    StageDetails.AddChild(Wrap(L("equipment-buffer-overview-hint"), Muted));
                    foreach (var source in sources)
                        StageDetails.AddChild(ReagentLink(source.Id, source.Quantity));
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
