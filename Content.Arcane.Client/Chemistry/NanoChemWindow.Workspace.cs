using System.Linq;
using Content.Arcane.Shared.Chemistry;
using Robust.Shared.Timing;

namespace Content.Arcane.Client.Chemistry;

public sealed partial class NanoChemWindow
{
    internal event Action<NanoChemWorkspace>? WorkspaceChanged;
    internal event Action<NanoChemWorkspace>? CatalogPositionChanged;
    internal event Action<NanoChemSettings>? SettingsChanged;
    private bool _applyingWorkspace;
    private bool _workspacePending;
    private bool _workspaceFullPending;
    private float _workspaceCooldown;
    private string? _restoredStage;
    private NanoChemWorkspace? _lastWorkspaceSent;

    private void QueueWorkspaceSave(bool full = false)
    {
        if (_applyingWorkspace || _catalogState == null)
            return;

        _workspacePending = true;
        _workspaceFullPending |= full;
    }

    private void SaveWorkspaceNow()
    {
        QueueWorkspaceSave(full: true);
        FlushWorkspace();
    }

    private void FlushWorkspace()
    {
        if (!_workspacePending || _applyingWorkspace)
            return;

        _workspacePending = false;
        var full = _workspaceFullPending;
        _workspaceFullPending = false;
        var query = NanoChemWorkspace.SanitizeCatalogQuery(CatalogQuery.Text);
        if (!full && _lastWorkspaceSent is { } last && last.Group == _selectedGroup)
        {
            // Search and paging do not change orders, preferred routes, or favorites.
            if (query == last.CatalogQuery && _catalogOffset == last.CatalogOffset && _catalogReagent == last.CatalogReagent)
                return;

            var position = last with { CatalogQuery = query, CatalogOffset = _catalogOffset, CatalogReagent = _catalogReagent };
            _lastWorkspaceSent = position;
            CatalogPositionChanged?.Invoke(position);
            return;
        }

        var current = new NanoChemWorkspace(
            _activeTab, query,
            _selectedGroup, _catalogOffset, _catalogReagent, _synthesisReagent, _graph.SelectedId ?? _restoredStage,
            DispenserMode.Pressed, ChemMasterMode.Pressed, VesselSelector.SelectedId,
            _orders.Select(order => new NanoChemOrder(order.Id, (int) (order.Quantity * 100))).ToArray(),
            _preferredRecipes.Take(NanoChemWorkspace.MaximumRoutes).Select(pair => new NanoChemRoute(pair.Key, pair.Value)).ToArray(),
            _favorites.Order(StringComparer.Ordinal).ToArray());
        var previous = _lastWorkspaceSent;
        if (previous != null && previous.Orders.SequenceEqual(current.Orders) &&
            previous.Routes.SequenceEqual(current.Routes) && previous.Favorites.SequenceEqual(current.Favorites))
        {
            // Records compare arrays by reference. Reuse equal arrays before comparing the scalar state.
            previous = previous with { Orders = current.Orders, Routes = current.Routes, Favorites = current.Favorites };
            if (previous == current)
                return;

            var withPosition = previous with
            {
                CatalogQuery = current.CatalogQuery,
                CatalogOffset = current.CatalogOffset,
                CatalogReagent = current.CatalogReagent,
            };
            if (withPosition == current)
            {
                _lastWorkspaceSent = current;
                CatalogPositionChanged?.Invoke(current);
                return;
            }
        }

        _lastWorkspaceSent = current;
        WorkspaceChanged?.Invoke(current);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        UpdateCatalogSearch(args.DeltaSeconds);
        UpdatePendingSettings(args.DeltaSeconds);
        _workspaceCooldown = Math.Max(0, _workspaceCooldown - args.DeltaSeconds);
        if (_workspacePending && _workspaceCooldown == 0)
        {
            FlushWorkspace();
            _workspaceCooldown = 0.25f;
        }
    }

    public override void Close()
    {
        CancelPresetOperation();
        FlushWorkspace();
        base.Close();
    }

    private void RestoreWorkspace(NanoChemWorkspace saved)
    {
        _orders.Clear();
        foreach (var order in saved.Orders)
            if (_catalog.Any(reagent => reagent.Id == order.Reagent))
                _orders.Add(new NanoChemPlanSolver.Amount(order.Reagent, order.Hundredths / 100m));

        _preferredRecipes.Clear();
        foreach (var route in saved.Routes)
            _preferredRecipes.TryAdd(route.Reagent, route.Reaction);
        _favorites.Clear();
        _favorites.UnionWith(saved.Favorites.Where(_allowedReagents.Contains));
        CatalogQuery.Text = saved.CatalogQuery;
        ClearQuery.Visible = saved.CatalogQuery.Length > 0;
        _selectedGroup = saved.Group is { } group && _entries.Any(reagent => reagent.Group.Id == group) ? group : null;
        _catalogOffset = saved.CatalogOffset;
        _catalogReagent = saved.CatalogReagent;
        _synthesisReagent = saved.SynthesisReagent;
        _restoredStage = saved.Stage;
        DispenserMode.Pressed = saved.Dispenser;
        ChemMasterMode.Pressed = saved.ChemMaster;
        SelectAvailableVessel(saved.Vessel);
        _activeTab = saved.Tab;
        RenderCategories();
        RenderCatalog();
        RenderFavorites();
        UpdatePlan();
        SwitchTab(saved.Tab);
        _lastWorkspaceSent = saved with { Group = _selectedGroup, CatalogQuery = CatalogQuery.Text,
            Vessel = VesselSelector.SelectedId, Favorites = _favorites.Order(StringComparer.Ordinal).ToArray() };
    }
}
