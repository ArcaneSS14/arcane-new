using Content.Arcane.Shared.Botany;
using Content.Shared.Chemistry.Reagent;

namespace Content.Arcane.Client.Botany;

[GenerateTypedNameReferences]
public sealed partial class PlantAnalyzerReportControl : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    private readonly List<(ProtoId<ReagentPrototype> Id, Label Name, Label Quantity)> _reagentRows = [];
    private bool _reagentsPopulated;
    private readonly List<(ProtoId<ReagentPrototype> Id, Label Name, Label Quantity)> _produceRows = [];
    private bool _producePopulated;
    private bool _produceHarvested;
    private bool _producePreserved;

    public PlantAnalyzerReportControl()
    {
        IoCManager.InjectDependencies(this);
        RobustXamlLoader.Load(this);
        UpdateState(new PlantAnalyzerReportState(null, null, null));
    }

    public void UpdateState(PlantAnalyzerReportState state)
    {
        TargetName.Text = state.TargetName ?? Loc.GetString("arcane-plant-analyzer-report");
        Unavailable.Visible = state.TargetName == null || state.Plant == null && state.Produce == null;
        Unavailable.Text = Loc.GetString(state.TargetName == null
            ? "arcane-plant-analyzer-unavailable" : "arcane-plant-analyzer-no-growing-plant");
        PlantStatus.Visible = state.Plant != null;
        TrayStatus.Visible = state.Tray != null;
        ProduceStatus.Visible = state.Produce != null;
        if (state.Produce is { } produce)
        {
            if (_produceHarvested != produce.Harvested || _producePreserved != produce.PreservesInitialMixture)
                _producePopulated = false;
            _produceHarvested = produce.Harvested;
            _producePreserved = produce.PreservesInitialMixture;
            ProduceTitle.Text = Loc.GetString(produce.Harvested
                ? "arcane-plant-analyzer-produce" : "arcane-plant-analyzer-expected-produce");
            UpdateReagents(ProduceReagents, _produceRows, ref _producePopulated, produce.Reagents,
                produce.Harvested ? "arcane-plant-analyzer-produce-empty" : produce.PreservesInitialMixture
                    ? "arcane-plant-analyzer-preserved-produce" : "arcane-plant-analyzer-expected-produce-empty");
        }
        if (state.Plant is { } plant)
        {
            PlantName.Text = plant.Name;
            Status.Text = Loc.GetString(plant.Dead ? "arcane-plant-analyzer-dead" : plant.Harvestable
                ? "arcane-plant-analyzer-harvestable" : "arcane-plant-analyzer-growing", ("age", plant.Age));
            Status.FontColorOverride = plant.Dead ? Color.OrangeRed : plant.Harvestable ? Color.LightGreen : null;
            Health.Text = Loc.GetString("arcane-plant-analyzer-health", ("current", plant.Health), ("max", plant.MaxHealth));
            HealthBar.Value = Fraction(plant.Health, plant.MaxHealth);
            Mutation.Text = Loc.GetString("arcane-plant-analyzer-mutation", ("current", plant.MutationLevel),
                ("max", plant.MaxMutationLevel));
        }

        if (state.Tray is not { } tray)
            return;

        Water.Text = Loc.GetString("arcane-plant-analyzer-water", ("current", tray.Water), ("max", tray.MaxWater));
        WaterBar.Value = Fraction(tray.Water, tray.MaxWater);
        Nutrition.Text = Loc.GetString("arcane-plant-analyzer-nutrition", ("current", tray.Nutrition), ("max", tray.MaxNutrition));
        NutritionBar.Value = Fraction(tray.Nutrition, tray.MaxNutrition);
        SetThreat(Weeds, tray.Weeds, tray.MaxWeeds);
        SetThreat(Pests, tray.Pests, tray.MaxPests);
        SetThreat(Toxins, tray.Toxins, tray.MaxToxins);

        UpdateReagents(Reagents, _reagentRows, ref _reagentsPopulated, tray.Reagents, "arcane-plant-analyzer-soil-empty");
    }

    private void UpdateReagents(BoxContainer container,
        List<(ProtoId<ReagentPrototype> Id, Label Name, Label Quantity)> rows, ref bool populated,
        List<PlantAnalyzerSoilReagent> reagents, string emptyKey)
    {
        var rebuild = !populated || reagents.Count != rows.Count;
        for (var i = 0; !rebuild && i < reagents.Count; i++)
            rebuild = reagents[i].Reagent != rows[i].Id;
        if (rebuild)
        {
            container.RemoveAllChildren();
            rows.Clear();
            populated = true;
            if (reagents.Count == 0)
                container.AddChild(new Label { Text = Loc.GetString(emptyKey) });
            foreach (var reagent in reagents)
            {
                var row = new BoxContainer { HorizontalExpand = true, SeparationOverride = 12 };
                var name = new Label { HorizontalExpand = true, ClipText = true };
                var quantity = new Label();
                row.AddChild(name);
                row.AddChild(quantity);
                container.AddChild(row);
                rows.Add((reagent.Reagent, name, quantity));
            }
        }
        for (var i = 0; i < reagents.Count; i++)
        {
            var reagent = reagents[i];
            var row = rows[i];
            row.Name.Text = _prototypes.Index(reagent.Reagent).LocalizedName;
            row.Name.ToolTip = row.Name.Text;
            row.Quantity.Text = Loc.GetString("arcane-plant-analyzer-quantity", ("quantity", reagent.Quantity.Float()));
        }
    }

    private static float Fraction(float value, float max) => max > 0f ? Math.Clamp(value / max, 0f, 1f) : 0f;

    private static void SetThreat(Label label, float current, float max)
    {
        label.Text = Loc.GetString("arcane-plant-analyzer-level", ("current", current), ("max", max));
        label.FontColorOverride = current > 0f ? Color.OrangeRed : null;
    }
}
