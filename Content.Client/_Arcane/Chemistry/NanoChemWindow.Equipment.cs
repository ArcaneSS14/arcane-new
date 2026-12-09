using System.Globalization;
using System.Linq;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.Chemistry;

public sealed partial class NanoChemWindow
{
    private static readonly int[] DispenserButtons = Enum.GetValues<ReagentDispenserDispenseAmount>()
        .Where(value => value != ReagentDispenserDispenseAmount.Max)
        .Select(value => (int) value).Distinct().OrderDescending().ToArray();
    private static readonly int[] ChemMasterButtons = Enum.GetValues<ChemMasterReagentAmount>()
        .Where(value => value != ChemMasterReagentAmount.All)
        .Select(value => (int) value).Distinct().OrderDescending().ToArray();

    private readonly List<(decimal Capacity, bool MachineSlot)> _vessels = [];
    private HashSet<string> _dispenserStock = new(StringComparer.Ordinal);

    private NanoChemPlanSolver.Equipment Equipment => new(
        DispenserMode.Pressed || ChemMasterMode.Pressed || VesselSelector.SelectedId > 0,
        VesselSelector.SelectedId > 0 ? _vessels[VesselSelector.SelectedId - 1].Capacity : null);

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
            _vessels.Add((capacity, machineSlot));
            VesselSelector.AddItem(Loc.GetString("nanochem-equipment-vessel-option",
                ("name", L(label)), ("capacity", Quantity(capacity))), _vessels.Count);
        }

        VesselSelector.SelectId(0);
        VesselSelector.OnItemSelected += args =>
        {
            VesselSelector.SelectId(args.Id);
            UpdatePlan();
        };
        DispenserMode.OnToggled += _ => UpdatePlan();
        ChemMasterMode.OnToggled += _ => UpdatePlan();
    }

    private void AddBatchDetails(NanoChemPlanSolver.Step step, string node)
    {
        if (step.Batches is not { Length: > 0 } batches)
            return;

        StageDetails.AddChild(Section(L("equipment-batches")));
        foreach (var batch in batches)
        {
            var panel = Stack(7);
            panel.AddChild(Wrap(Loc.GetString("nanochem-equipment-batch",
                ("count", batch.Repeat), ("yield", Quantity(batch.Output)), ("peak", Quantity(batch.Peak))), Amber));

            bool Intermediate(string id) => _stageDependencies.TryGetValue(node, out var links) && links.ContainsKey(id);
            bool Dispensable(string id) => DispenserMode.Pressed && !Intermediate(id) && _dispenserStock.Contains(id);
            var trigger = batch.Inputs.Length > 1
                ? batch.Inputs.Where(input => !input.Catalyst && Dispensable(input.Id)
                    && DispenserButtons.Contains((int) input.Amount))
                    .OrderByDescending(input => input.Amount).FirstOrDefault().Id
                : null;
            foreach (var input in batch.Inputs.OrderBy(input => input.Id == trigger))
            {
                var prefix = input.Catalyst ? L("catalyst-prefix") : string.Empty;
                panel.AddChild(ReagentLink(input.Id, input.Amount, prefix));
                if (Dispensable(input.Id) && NanoChemDoses.TrySplit(input.Amount, DispenserButtons, out var dose))
                    panel.AddChild(Wrap(Loc.GetString(input.Id == trigger ? "nanochem-equipment-dose-last" : "nanochem-equipment-dose",
                        ("buttons", FormatDoses(dose))), Muted));
                else if (Intermediate(input.Id))
                {
                    if (ChemMasterMode.Pressed && NanoChemDoses.TrySplit(input.Amount, ChemMasterButtons, out var transfer))
                        panel.AddChild(Wrap(Loc.GetString("nanochem-equipment-buffer-dose", ("buttons", FormatDoses(transfer))), Muted));
                    else
                        panel.AddChild(Wrap(Loc.GetString("nanochem-equipment-measure-previous", ("amount", Quantity(input.Amount))), Muted));
                }
            }

            foreach (var product in batch.Products.Where(product => product.Id != step.Output.Id))
                panel.AddChild(ReagentLink(product.Id, product.Quantity, L("byproduct-prefix")));
            if (step.Recipe.Products.Length > 1)
                panel.AddChild(Wrap(L(ChemMasterMode.Pressed ? "equipment-isolate-buffer" : "equipment-isolate"), Amber));

            StageDetails.AddChild(Backed(panel, DarkCard));
        }

        StageDetails.AddChild(Wrap(L("equipment-clean"), Muted));
        if (VesselSelector.SelectedId > 0 && !_vessels[VesselSelector.SelectedId - 1].MachineSlot
            && (DispenserMode.Pressed || ChemMasterMode.Pressed))
            StageDetails.AddChild(Wrap(L("equipment-slot"), Muted));
    }

    private static string FormatDoses((int Button, int Repeat)[] doses) => string.Join(" + ", doses.Select(dose =>
        dose.Repeat == 1
            ? dose.Button.ToString(CultureInfo.CurrentCulture)
            : Loc.GetString("nanochem-equipment-clicks", ("count", dose.Repeat), ("dose", dose.Button))));
}
