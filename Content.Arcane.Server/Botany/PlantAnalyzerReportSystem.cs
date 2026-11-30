using System.Linq;
using Content.Arcane.Shared.Botany;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Trauma.Shared.Botany.PlantAnalyzer;
using Robust.Server.GameObjects;

namespace Content.Arcane.Server.Botany;

/// <summary>
/// Builds reports while the analyzer UI is open and its scanned target is nearby.
/// </summary>
public sealed partial class PlantAnalyzerReportSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private BotanySystem _botany = default!;

    private readonly HashSet<EntityUid> _open = [];
    private float _untilRefresh;
    private const float ScanRange = 3f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlantAnalyzerComponent, BoundUIOpenedEvent>(OnOpen);
        SubscribeLocalEvent<PlantAnalyzerComponent, BoundUIClosedEvent>(OnClose);
        SubscribeLocalEvent<PlantAnalyzerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<PlantAnalyzerComponent, PlantAnalyzerScannedEvent>(OnScanned);
    }

    private void OnOpen(Entity<PlantAnalyzerComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!args.UiKey.Equals(PlantAnalyzerUiKey.Key))
            return;
        _open.Add(ent);
        Refresh(ent);
    }

    private void OnClose(Entity<PlantAnalyzerComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey.Equals(PlantAnalyzerUiKey.Key) && !_ui.IsUiOpen(ent.Owner, PlantAnalyzerUiKey.Key))
            _open.Remove(ent);
    }

    private void OnShutdown(Entity<PlantAnalyzerComponent> ent, ref ComponentShutdown args)
        => _open.Remove(ent);

    private void OnScanned(Entity<PlantAnalyzerComponent> ent, ref PlantAnalyzerScannedEvent args)
    {
        if (_open.Contains(ent))
            Refresh(ent);
    }

    public override void Update(float frameTime)
    {
        if (_open.Count == 0)
            return;
        _untilRefresh -= frameTime;
        if (_untilRefresh > 0f)
            return;
        _untilRefresh = 1f;

        foreach (var uid in _open)
        {
            if (TryComp<PlantAnalyzerComponent>(uid, out var analyzer))
                Refresh((uid, analyzer));
        }
    }

    private void Refresh(Entity<PlantAnalyzerComponent> ent)
    {
        if (ent.Comp.Scanned is not { } target || TerminatingOrDeleted(target) ||
            !_transform.InRange(ent.Owner, target, ScanRange))
        {
            _ui.SetUiState(ent.Owner, PlantAnalyzerUiKey.Key, new PlantAnalyzerReportState(null, null, null));
            return;
        }

        PlantAnalyzerTrayReport? trayReport = null;
        if (TryComp<PlantTrayComponent>(target, out var tray))
        {
            List<PlantAnalyzerSoilReagent> reagents = [];
            if (_solutions.ResolveSolution(target, tray.SoilSolutionName, ref tray.SoilSolution, out var solution))
            {
                reagents = ReadReagents(solution);
            }

            trayReport = new PlantAnalyzerTrayReport(tray.WaterLevel, tray.MaxWaterLevel,
                tray.NutritionLevel, tray.MaxNutritionLevel, tray.WeedLevel, tray.MaxWeedLevel,
                tray.PestLevel, tray.MaxPestLevel, tray.ToxinLevel, tray.MaxToxinLevel, reagents);
        }

        // Follow the tray's current occupant: harvested, removed and replanted plants must not leave stale health.
        var plantUid = tray != null ? tray.PlantEntity : ent.Comp.Plant;
        PlantAnalyzerPlantReport? plantReport = null;
        if (TryComp<PlantHolderComponent>(plantUid, out var holder) &&
            TryComp<PlantComponent>(plantUid, out var plant))
        {
            plantReport = new PlantAnalyzerPlantReport(Name(plantUid!.Value), holder.Age, holder.Health,
                plant.Endurance, holder.Dead, holder.ReadyForHarvest,
                holder.MutationLevels.Count == 0 ? 0f : holder.MutationLevels.Values.Max(), holder.MaxMutationLevel);
        }

        PlantAnalyzerProduceReport? produceReport = null;
        if (TryComp<ProduceComponent>(target, out var produce))
        {
            var reagents = _solutions.TryGetSolution(target, produce.TargetSolution, out _, out var food)
                ? ReadReagents(food) : [];
            produceReport = new PlantAnalyzerProduceReport(true, reagents);
        }
        else if (_botany.TryGetPlantComponent<PlantComponent>(plantUid, ent.Comp.Seed, out var outputPlant) &&
                 _botany.TryGetPlantComponent<PlantChemicalsComponent>(plantUid, ent.Comp.Seed, out var chemicals))
        {
            var reagents = chemicals.Chemicals.Select(chem => new PlantAnalyzerSoilReagent(chem.Key,
                    _botany.GetProduceReagentQuantity(chem.Value, outputPlant.Potency)))
                .Where(reagent => reagent.Quantity > FixedPoint2.Zero)
                .OrderBy(reagent => reagent.Reagent.Id).ToList();
            // Some products retain an initial/random mixture instead of this empty chemical list.
            var preservesMixture = chemicals.Chemicals.Count == 0 &&
                _botany.TryGetPlantComponent<PlantDataComponent>(plantUid, ent.Comp.Seed, out var data) &&
                data.ProductPrototypes.Any(product =>
                    _botany.TryGetPlantComponent<ProduceComponent>(null, product, out var productData) &&
                    productData.PreserveSolutionWhenNoChemicals);
            produceReport = new PlantAnalyzerProduceReport(false, reagents, preservesMixture);
        }

        _ui.SetUiState(ent.Owner, PlantAnalyzerUiKey.Key,
            new PlantAnalyzerReportState(Name(target), plantReport, trayReport, produceReport));
    }

    // Combine reagent variants without exposing their internal data.
    private static List<PlantAnalyzerSoilReagent> ReadReagents(Solution solution) => solution.Contents
        .GroupBy(reagent => reagent.Reagent.Prototype)
        .Select(group => new PlantAnalyzerSoilReagent(group.Key,
            group.Aggregate(FixedPoint2.Zero, (quantity, reagent) => quantity + reagent.Quantity)))
        .OrderBy(reagent => reagent.Reagent.Id).ToList();
}
