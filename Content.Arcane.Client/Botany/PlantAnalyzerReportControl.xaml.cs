using Content.Arcane.Shared.Botany;
using Content.Shared.Chemistry.Reagent;

namespace Content.Arcane.Client.Botany;

[GenerateTypedNameReferences]
public sealed partial class PlantAnalyzerReportControl : BoxContainer
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    private readonly List<(ProtoId<ReagentPrototype> Id, Label Name, Label Quantity)> _reagentRows = [];
    private bool _reagentsPopulated;

    public PlantAnalyzerReportControl()
    {
        IoCManager.InjectDependencies(this);
        RobustXamlLoader.Load(this);
        UpdateState(new PlantAnalyzerReportState(null, null, null));
    }

    public void UpdateState(PlantAnalyzerReportState state)
    {
        TargetName.Text = state.TargetName ?? Loc.GetString("arcane-plant-analyzer-report");
        Unavailable.Visible = state.TargetName == null || state.Plant == null;
        Unavailable.Text = Loc.GetString(state.TargetName == null
            ? "arcane-plant-analyzer-unavailable" : "arcane-plant-analyzer-no-growing-plant");
        PlantStatus.Visible = state.Plant != null;
        TrayStatus.Visible = state.Tray != null;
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

        var rebuild = !_reagentsPopulated || tray.Reagents.Count != _reagentRows.Count;
        for (var i = 0; !rebuild && i < tray.Reagents.Count; i++)
            rebuild = tray.Reagents[i].Reagent != _reagentRows[i].Id;
        if (rebuild)
        {
            Reagents.RemoveAllChildren();
            _reagentRows.Clear();
            _reagentsPopulated = true;
            if (tray.Reagents.Count == 0)
                Reagents.AddChild(new Label { Text = Loc.GetString("arcane-plant-analyzer-soil-empty") });
            foreach (var reagent in tray.Reagents)
            {
                var row = new BoxContainer { HorizontalExpand = true, SeparationOverride = 12 };
                var name = new Label { HorizontalExpand = true, ClipText = true };
                var quantity = new Label();
                row.AddChild(name);
                row.AddChild(quantity);
                Reagents.AddChild(row);
                _reagentRows.Add((reagent.Reagent, name, quantity));
            }
        }
        for (var i = 0; i < tray.Reagents.Count; i++)
        {
            var reagent = tray.Reagents[i];
            var row = _reagentRows[i];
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
