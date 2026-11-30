using System.Linq;
using Content.Arcane.Shared.Botany;
using Content.Shared.Botany.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.FixedPoint;
using Content.Trauma.Shared.Botany.PlantAnalyzer;
using Robust.Server.GameObjects;

namespace Content.Arcane.Server.Botany;

/// <summary>
/// Sends soil chemistry only to viewers of an analyzer, while its scanned target is nearby.
/// </summary>
public sealed partial class PlantAnalyzerReportSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;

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
                // Combine reagent variants for display without exposing their internal data.
                reagents = solution.Contents.GroupBy(r => r.Reagent.Prototype)
                    .Select(g => new PlantAnalyzerSoilReagent(g.Key, g.Aggregate(FixedPoint2.Zero,
                        (quantity, reagent) => quantity + reagent.Quantity)))
                    .OrderBy(r => r.Reagent.Id).ToList();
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

        _ui.SetUiState(ent.Owner, PlantAnalyzerUiKey.Key,
            new PlantAnalyzerReportState(Name(target), plantReport, trayReport));
    }
}
