using System.Globalization;
using System.Linq;
using Content.Arcane.Shared.Chemistry;
using Content.Client.Localizations;
using Content.Client.UserInterface.Controls;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers;
using Content.Shared.EntityTable;
using Content.Shared.StatusIcon;

namespace Content.Arcane.Client.Chemistry;

/// <summary>
/// Presents the server-approved catalog, local synthesis plans and shared terminal workspace.
/// </summary>
[GenerateTypedNameReferences]
public sealed partial class NanoChemWindow : FancyWindow
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private DynamicLocalizationManager _localization = default!;

    private const int SearchLimit = 72;
    private static readonly EntProtoId ChemDispenserPrototype = "ChemDispenser";
    private static readonly ProtoId<JobIconPrototype> ChemistIconPrototype = "JobIconChemist";
    private NanoChemPlanSolver? _solver;
    private NanoChemPlanSolver.Plan? _plan;
    private ReactionPrototype[] _recipes = [];
    private readonly HashSet<string> _usableReagents = new(StringComparer.Ordinal);
    private readonly HashSet<string> _allowedReagents = new(StringComparer.Ordinal);
    private NanoChemUiState? _catalogState;
    private readonly List<NanoChemPlanSolver.Amount> _orders = [];
    private (string Id, string Name)[] _catalog = [];
    private string? _selected;

    public NanoChemWindow()
    {
        RobustXamlLoader.Load(this);
        SetSize = new(955, 620);
        IoCManager.InjectDependencies(this);
        if (_prototypes.TryIndex(ChemistIconPrototype, out var icon))
            ChemistIcon.Texture = _entities.System<SpriteSystem>().Frame0(icon.Icon);
        InitializeTerminal();
        CatalogQuery.IsValid = NanoChemWorkspace.IsValidCatalogQuery;
        Query.IsValid = text => text.Length <= NanoChemWorkspace.MaximumText;
        foreach (var value in new[] { 25, 50, 100, 250, 500 })
        {
            var volumeButton = new Button { Text = value.ToString(CultureInfo.CurrentCulture), HorizontalExpand = true };
            volumeButton.OnPressed += _ =>
            {
                Volume.Text = value.ToString(CultureInfo.CurrentCulture);
                RefreshAddButton();
            };
            QuickVolumes.AddChild(volumeButton);
        }

        TogglePicker.OnPressed += _ => ShowPicker(!PickerPanel.Visible);
        ClearOrders.OnPressed += _ =>
        {
            _orders.Clear();
            SaveWorkspaceNow();
            UpdatePlan();
        };
        Query.OnTextChanged += _ => RefreshMatches();
        Volume.OnTextChanged += _ => RefreshAddButton();
        Volume.OnTextEntered += _ => AddSelected();
        Matches.OnItemSelected += args =>
        {
            _selected = Matches[args.ItemIndex].Metadata as string;
            RefreshAddButton();
        };
        Matches.OnItemDeselected += _ =>
        {
            _selected = null;
            RefreshAddButton();
        };
        AddOrder.OnPressed += _ => AddSelected();
    }

    internal void SetCatalog(NanoChemUiState state, bool refreshCatalog = false)
    {
        if (!refreshCatalog && ReferenceEquals(_catalogState, state))
            return;

        var loadWorkspace = !refreshCatalog;
        _catalogState = state;
        var previousApplying = _applyingWorkspace;
        _applyingWorkspace = true;
        try
        {
            // Prototype reloads rebuild recipe data, not settings last acknowledged separately by the server.
            if (!refreshCatalog)
                ApplySettings(state.Settings, state.CanEditSettings);
            _allowedReagents.Clear();
            _usableReagents.Clear();
            _recipes = [];
            if (_prototypes.TryIndex(state.Catalog, out var catalog))
            {
                foreach (var reagent in catalog.GetReagents(_prototypes, state.ShowRestricted))
                    _allowedReagents.Add(reagent.ID);
                foreach (var reagent in _prototypes.EnumeratePrototypes<ReagentPrototype>())
                    if (!catalog.IsRestricted(reagent, state.ShowRestricted))
                        _usableReagents.Add(reagent.ID);
                _recipes = catalog.GetRecipes(_prototypes, state.ShowRestricted).ToArray();
            }

            _favorites.IntersectWith(_allowedReagents);
            _dispenserStock = ReadDispenserStock();
            _solver = new NanoChemPlanSolver(ReadRecipes(_recipes), _dispenserStock);
            RefreshLocalizedCatalog();
            _orders.RemoveAll(order => !_allowedReagents.Contains(order.Id) || !_catalog.Any(entry => entry.Id == order.Id));
            TogglePicker.Disabled = _catalog.Length == 0;
            RefreshCatalogLicense();

            RefreshTerminalCatalog(render: !loadWorkspace);
            if (loadWorkspace)
                RestoreWorkspace(state.Workspace);
            else
            {
                if (PickerPanel.Visible)
                    RefreshMatches();
                UpdatePlan();
            }
        }
        finally
        {
            _applyingWorkspace = previousApplying;
        }
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        _prototypes.PrototypesReloaded += OnPrototypesReloaded;
    }

    protected override void ExitedTree()
    {
        CancelPresetOperation();
        _localization.CultureChanged -= OnCultureChanged;
        _prototypes.PrototypesReloaded -= OnPrototypesReloaded;
        base.ExitedTree();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        var entitiesChanged = args.TryGetModified<EntityPrototype>(out var entities);
        var vesselsChanged = entitiesChanged && VesselOptions.Any(vessel => entities!.Contains(vessel.Prototype.Id));
        var dispenserChanged = entitiesChanged && entities!.Contains(ChemDispenserPrototype.Id);
        var methodsChanged = args.WasModified<MixingCategoryPrototype>();
        if (vesselsChanged)
            RebuildVessels(VesselSelector.SelectedId);
        if (methodsChanged)
            _methodIcons.Clear();

        if (_catalogState != null && (vesselsChanged || dispenserChanged || methodsChanged ||
            args.WasModified<NanoChemCatalogPrototype>() || args.WasModified<ReactionPrototype>() ||
            args.WasModified<ReagentPrototype>()))
            SetCatalog(_catalogState, refreshCatalog: true);
        else if (entitiesChanged && _catalogReagent != null)
            RenderCatalog(CatalogScroll.GetScrollValue());
    }

    private void OnCultureChanged(CultureInfo previous, CultureInfo current)
    {
        var previousApplying = _applyingWorkspace;
        _applyingWorkspace = true;
        try
        {
            Title = L("title");
            TerminalName.Text = L("header");
            TerminalDescription.Text = L("subtitle");
            VesselLabel.Text = L("equipment-vessel");
            OrdersHeading.Text = L("orders");
            StockHeading.Text = L("stock");
            VolumeUnit.Text = L("unit");
            DispenserMode.Text = L("equipment-dispenser");
            DispenserMode.ToolTip = L("equipment-dispenser-tip");
            ChemMasterMode.Text = L("equipment-chemmaster");
            ChemMasterMode.ToolTip = L("equipment-chemmaster-tip");
            CatalogQuery.PlaceHolder = Query.PlaceHolder = L("search");
            ClearQuery.ToolTip = L("clear-search");
            TogglePicker.Text = L(PickerPanel.Visible ? "hide-picker" : "choose");
            ClearOrders.Text = L("clear");
            Volume.ToolTip = L("volume-tip");
            AddOrder.Text = L("add");
            NoOrders.Text = L("no-orders");
            NoStock.Text = L("no-stock");
            for (var i = 0; i < _tabLabels.Count; i++)
                _tabLabels[i].Text = L(TabPresentation[i].Key);

            _graph.FitText = L("reset-view");
            _graph.ZoomInText = L("zoom-in");
            _graph.ZoomOutText = L("zoom-out");
            _graph.FoldText = L("fold");
            _graph.UnfoldText = L("unfold");
            RefreshEquipmentLabels(VesselSelector.SelectedId);
            RefreshCatalogLicense();
            RefreshLocalizedCatalog();
            RefreshTerminalCatalog();
            if (PickerPanel.Visible)
            {
                var selected = _selected;
                if (selected != null)
                    Query.Text = ReagentName(selected);
                RefreshMatches(selected);
            }
            if (_catalogState != null)
                ApplySettings(_terminalSettings, _canEditSettings, force: true);
            UpdatePlan();
            if (_activeTab == NanoChemTab.Synthesis && _solver == null)
            {
                _graphRevision++;
                RenderSynthesis();
            }
            UpdateFooter();
        }
        finally
        {
            _applyingWorkspace = previousApplying;
        }
    }

    private void RefreshLocalizedCatalog()
    {
        _catalog = _solver?.Products.Where(_allowedReagents.Contains)
            .Select(id => (Id: id, Name: ReagentName(id)))
            .OrderBy(reagent => reagent.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray() ?? [];
    }

    private void RefreshCatalogLicense()
    {
        var unlocked = _catalogState?.ShowRestricted == true;
        CatalogSubtitle.Text = L(unlocked ? "license-emagged" : "license");
        CatalogSubtitle.FontColorOverride = unlocked ? Color.FromHex("#FFA095") : Color.FromHex("#A0C98F");
    }

    private static IEnumerable<NanoChemPlanSolver.Recipe> ReadRecipes(IEnumerable<ReactionPrototype> reactions)
    {
        foreach (var reaction in reactions)
        {
            yield return new NanoChemPlanSolver.Recipe(reaction.ID,
                reaction.Reactants.Where(pair => pair.Value.Amount > 0)
                    .Select(pair => new NanoChemPlanSolver.Ingredient(pair.Key.Id, (decimal) pair.Value.Amount.Double(), pair.Value.Catalyst))
                    .ToArray(),
                reaction.Products.Where(pair => pair.Value > 0)
                    .Select(pair => new NanoChemPlanSolver.Amount(pair.Key.Id, (decimal) pair.Value.Double())).ToArray(),
                reaction.MinimumTemperature, reaction.MaximumTemperature,
                reaction.MixingCategories?.Select(category => category.Id).ToArray() ?? [],
                reaction.Quantized, reaction.Source, reaction.Priority);
        }
    }

    private HashSet<string> ReadDispenserStock()
    {
        var stock = new HashSet<string>(StringComparer.Ordinal);
        if (!_prototypes.TryIndex(ChemDispenserPrototype, out var dispenser)
            || !dispenser.TryComp(out EntityTableContainerFillComponent? fill, _factory))
            return stock;

        var table = _entities.System<EntityTableSystem>();
        foreach (var selector in fill.Containers.Values)
        {
            foreach (var (spawn, _) in table.ListSpawns(selector))
            {
                if (!_prototypes.TryIndex(spawn, out var jug)
                    || !jug.TryComp(out SolutionComponent? source, _factory))
                    continue;

                foreach (var reagent in source.Solution.Contents)
                    stock.Add(reagent.Reagent.Prototype);
            }
        }

        return stock;
    }

    private void ShowPicker(bool visible, string? reagent = null)
    {
        PickerPanel.Visible = visible;
        TogglePicker.Text = Loc.GetString(visible ? "nanochem-hide-picker" : "nanochem-choose");
        if (!visible)
            return;

        Query.Text = reagent == null ? string.Empty : ReagentName(reagent);
        RefreshMatches();
        if (reagent != null)
        {
            _selected = reagent;
            RefreshAddButton();
        }
        Query.GrabKeyboardFocus();
    }

    private void RefreshMatches(string? selected = null)
    {
        Matches.Clear();
        _selected = null;
        var query = Query.Text.Trim();
        foreach (var candidate in _catalog.Where(entry =>
                     entry.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
                      ).Take(SearchLimit))
        {
            var item = new ItemList.Item(Matches) { Text = candidate.Name, Metadata = candidate.Id };
            Matches.Add(item);
            if (candidate.Id == selected)
                item.Selected = true;
        }

        RefreshAddButton();
    }

    private bool TryGetVolume(out decimal amount)
    {
        var input = Volume.Text.Replace(',', '.');
        return decimal.TryParse(input, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount)
            && amount > 0 && amount <= NanoChemPlanSolver.MaximumVolume
            && decimal.Round(amount, 2) == amount;
    }

    private void RefreshAddButton()
    {
        AddOrder.Disabled = _selected == null || !TryGetVolume(out _);
    }

    private void AddSelected()
    {
        if (_selected is not { } id || !_catalog.Any(entry => entry.Id == id) || !TryGetVolume(out var amount))
            return;

        var index = _orders.FindIndex(order => order.Id == id);
        if (index >= 0)
        {
            var total = _orders[index].Quantity + amount;
            if (total > NanoChemPlanSolver.MaximumVolume)
            {
                Status.Text = Loc.GetString("nanochem-limit");
                return;
            }

            _orders[index] = new NanoChemPlanSolver.Amount(id, total);
        }
        else
        {
            if (_orders.Count >= NanoChemPlanSolver.MaximumOrders)
            {
                Status.Text = Loc.GetString("nanochem-limit");
                return;
            }

            _orders.Add(new NanoChemPlanSolver.Amount(id, amount));
        }

        ShowPicker(false);
        SaveWorkspaceNow();
        UpdatePlan();
    }

    private string ReagentName(string id) =>
        _prototypes.TryIndex<ReagentPrototype>(id, out var prototype) ? prototype.LocalizedName : Loc.GetString("nanochem-unknown");

    private static string Quantity(decimal quantity) =>
        Loc.GetString("nanochem-quantity", ("amount", quantity.ToString("0.##", CultureInfo.CurrentCulture)));
}
