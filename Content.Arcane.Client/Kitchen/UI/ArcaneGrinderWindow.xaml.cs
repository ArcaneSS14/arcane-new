using System.Globalization;
using System.Linq;
using Content.Client.Localizations;
using Content.Client.UserInterface.Controls;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.Components;
using Content.Shared.Kitchen.EntitySystems;
using Content.Shared.Power.EntitySystems;

namespace Content.Arcane.Client.Kitchen.UI;

/// <summary>
/// Shows the grinder's contents and sends its existing actions through the bound UI.
/// </summary>
[GenerateTypedNameReferences]
public sealed partial class ArcaneGrinderWindow : FancyWindow
{
    [Dependency] private DynamicLocalizationManager _localization = default!;
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly ItemSlotsSystem _slots;
    private readonly SharedPowerReceiverSystem _power;
    private readonly SharedReagentGrinderSystem _grinder;
    private readonly SharedSolutionContainerSystem _solutions;
    private readonly List<EntityUid> _displayedIngredients = [];
    private readonly List<Button> _ingredientButtons = [];
    private readonly List<ReagentQuantity> _displayedReagents = [];
    private EntityUid _owner;
    private int _displayedCapacity = -1;

    public event Action? OnToggleAuto;
    public event Action? OnGrind;
    public event Action? OnJuice;
    public event Action? OnEjectAll;
    public event Action? OnEjectBeaker;
    public event Action<EntityUid>? OnEjectChamber;

    public ArcaneGrinderWindow()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        _slots = _entities.System<ItemSlotsSystem>();
        _power = _entities.System<SharedPowerReceiverSystem>();
        _grinder = _entities.System<SharedReagentGrinderSystem>();
        _solutions = _entities.System<SharedSolutionContainerSystem>();

        AutoModeButton.OnPressed += _ => OnToggleAuto?.Invoke();
        GrindButton.OnPressed += _ => OnGrind?.Invoke();
        JuiceButton.OnPressed += _ => OnJuice?.Invoke();
        ChamberEjectButton.OnPressed += _ => OnEjectAll?.Invoke();
        BeakerEjectButton.OnPressed += _ => OnEjectBeaker?.Invoke();

        ReloadLocalization();
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _localization.CultureChanged += OnCultureChanged;
        ReloadLocalization();
        UpdateUi(refreshText: true);
    }

    protected override void ExitedTree()
    {
        _localization.CultureChanged -= OnCultureChanged;
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo before, CultureInfo after)
    {
        ReloadLocalization();
        UpdateUi(refreshText: true);
    }

    private void ReloadLocalization()
    {
        Title = Loc.GetString("grinder-menu-title");
        AutoModeLabel.Text = Loc.GetString("grinder-menu-auto-label");
        ManualModeLabel.Text = Loc.GetString("grinder-menu-manual-label");
        SolutionLabel.Text = Loc.GetString("arcane-grinder-solution");
        ChamberLabel.Text = Loc.GetString("grinder-menu-chamber-content-box-label");
        BeakerLabel.Text = Loc.GetString("arcane-grinder-beaker");
        WarningLabel.Text = Loc.GetString("arcane-grinder-warning");
        GrindButton.Text = Loc.GetString("grinder-menu-grind-button");
        JuiceButton.Text = Loc.GetString("grinder-menu-juice-button");
        ChamberEmptyLabel.Text = Loc.GetString("arcane-grinder-chamber-empty");
        ChamberEjectButton.Text = Loc.GetString("grinder-menu-chamber-content-box-button");
        BeakerEjectButton.Text = Loc.GetString("grinder-menu-beaker-content-box-button");
        FlowArrow.ToolTip = Loc.GetString("arcane-grinder-flow");
    }

    /// <summary>
    /// Attaches the window to a grinder and initializes its display.
    /// </summary>
    public void SetEntity(EntityUid owner)
    {
        _owner = owner;
        UpdateUi();
    }

    /// <summary>
    /// Refreshes the controls using the grinder, its containers and the beaker solution.
    /// </summary>
    public void UpdateUi() => UpdateUi(refreshText: false);

    private void UpdateUi(bool refreshText)
    {
        if (!_entities.TryGetComponent<ReagentGrinderComponent>(_owner, out var component))
            return;

        var ingredients = component.InputContainer.ContainedEntities;
        var active = _grinder.IsActive((_owner, component));
        var beaker = _slots.GetItemOrNull(_owner, ReagentGrinderComponent.BeakerSlotId);
        var canProcess = !active && ingredients.Count > 0 && beaker.HasValue && _power.IsPowered(_owner);

        ChamberEjectButton.Disabled = active || ingredients.Count == 0;
        BeakerEjectButton.Disabled = active || !beaker.HasValue;
        GrindButton.Disabled = !canProcess || !ingredients.All(entity => _grinder.CanGrind(entity));
        JuiceButton.Disabled = !canProcess || !ingredients.All(entity => _grinder.CanJuice(entity));
        GrindButton.Modulate = active && component.Program == GrinderProgram.Grind ? Color.PaleGreen : Color.White;
        JuiceButton.Modulate = active && component.Program == GrinderProgram.Juice ? Color.PaleGreen : Color.White;

        AutoModeButton.Text = Loc.GetString(component.AutoMode switch
        {
            GrinderAutoMode.Grind => "grinder-menu-grind-button",
            GrinderAutoMode.Juice => "grinder-menu-juice-button",
            _ => "grinder-menu-auto-button-off",
        });

        UpdateChamber(ingredients, component.StorageMaxEntities, active, refreshText);
        UpdateBeaker(beaker, refreshText);
    }

    private void UpdateChamber(IReadOnlyList<EntityUid> ingredients, int capacity, bool active, bool refreshText)
    {
        if (refreshText || _displayedCapacity != capacity || !_displayedIngredients.SequenceEqual(ingredients))
        {
            _displayedCapacity = capacity;
            _displayedIngredients.Clear();
            _displayedIngredients.AddRange(ingredients);
            _ingredientButtons.Clear();
            ChamberGrid.Children.Clear();

            foreach (var ingredient in ingredients)
            {
                if (!_entities.TryGetComponent<MetaDataComponent>(ingredient, out var metadata))
                    continue;

                var button = CreateIngredient(ingredient, metadata.EntityName);
                button.OnPressed += _ => OnEjectChamber?.Invoke(ingredient);
                _ingredientButtons.Add(button);
                ChamberGrid.AddChild(button);
            }

            for (var index = ChamberGrid.ChildCount; index < capacity; index++)
                ChamberGrid.AddChild(CreateEmptySlot());

            ChamberEmptyLabel.Visible = _ingredientButtons.Count == 0;
        }

        foreach (var button in _ingredientButtons)
            button.Disabled = active;
    }

    private void UpdateBeaker(EntityUid? beaker, bool refreshText)
    {
        var hasBeaker = beaker is { } uid && _entities.TryGetComponent<MetaDataComponent>(uid, out _);
        BeakerPreview.Visible = hasBeaker;
        BeakerPreview.SetEntity(hasBeaker ? beaker : null);
        BeakerNameLabel.Text = hasBeaker
            ? _entities.GetComponent<MetaDataComponent>(beaker!.Value).EntityName
            : Loc.GetString("arcane-grinder-no-beaker");
        BeakerNameLabel.ToolTip = BeakerNameLabel.Text;

        if (hasBeaker && _solutions.TryGetFitsInDispenser(beaker!.Value, out _, out var solution))
        {
            BeakerVolumeLabel.Text = Loc.GetString("arcane-grinder-volume",
                ("current", solution.Volume), ("capacity", solution.MaxVolume));
            UpdateReagents(solution.Contents, refreshText);
        }
        else
        {
            BeakerVolumeLabel.Text = string.Empty;
            UpdateReagents([], refreshText);
        }

        BeakerEmptyLabel.Visible = _displayedReagents.Count == 0;
        BeakerEmptyLabel.Text = Loc.GetString(hasBeaker
            ? "grinder-menu-beaker-content-box-is-empty"
            : "arcane-grinder-no-beaker");
    }

    private void UpdateReagents(IReadOnlyList<ReagentQuantity> reagents, bool refreshText)
    {
        if (!refreshText && _displayedReagents.SequenceEqual(reagents))
            return;

        _displayedReagents.Clear();
        _displayedReagents.AddRange(reagents);
        BeakerContents.Children.Clear();

        foreach (var reagent in reagents)
        {
            _prototypes.TryIndex(reagent.Reagent.Prototype, out var prototype);
            BeakerContents.AddChild(CreateReagentRow(reagent, prototype, BeakerContents.ChildCount));
        }
    }
}
