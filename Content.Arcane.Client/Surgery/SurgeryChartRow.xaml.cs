using Content.Client._Arcane.Medical;
using System.Globalization;
using Content.Client.Stylesheets.Stylesheets;
using Content.Medical.Common.Surgery.Tools;
using Robust.Client.ResourceManagement;

using ArcaneStylesheet = Content.Arcane.Client.StyleSheets.Stylesheet;
using StyleClass = Content.Client.Stylesheets.StyleClass;

namespace Content.Arcane.Client.Surgery;

[GenerateTypedNameReferences]
public sealed partial class SurgeryChartRow : BoxContainer
{
    private static readonly Color AvailableColor = Color.FromHex("#5FBF6A");
    private static readonly Color StartedColor = Color.FromHex("#E0A93F");
    private static readonly Color ClosingColor = Color.FromHex("#4FA3E0");
    private static readonly Color CompleteColor = Color.FromHex("#3E6B47");

    [Dependency] private IResourceCache _resCache = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    private readonly List<ContainerButton> _steps = new();
    private readonly List<StyleBoxTexture> _stepBoxes = new();
    private readonly Texture _idleStep;
    private readonly Texture _borderedStep;
    private readonly List<Label> _checks = new();
    private readonly List<TextureRect> _icons = new();
    private readonly List<SurgeryChartStep> _shownSteps = new();
    private readonly StyleBoxFlat _stripe = new();
    private readonly StyleBoxFlat _headerStyle = new(MedicalChartPalette.Button);
    private SurgeryChartOperation? _entry;
    private CultureInfo? _headerCulture;
    private CultureInfo? _stepCulture;
    private bool _headerSelected;
    private bool _headerHovered;

    internal event Action<SurgeryChartStep>? OnStepSelected;

    public SurgeryChartRow()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        _idleStep = _resCache.GetResource<TextureResource>(NanotrasenStylesheet.TextureRoot / "button.svg.96dpi.png");
        _borderedStep = _resCache.GetResource<TextureResource>(ArcaneStylesheet.TextureRoot / "button_bordered.svg.96dpi.png");
        Stripe.PanelOverride = _stripe;
        Header.StyleBoxOverride = _headerStyle;
        Header.ModulateSelfOverride = Color.White;
        Header.OnMouseEntered += _ => SetHeaderVisual(_headerSelected, true);
        Header.OnMouseExited += _ => SetHeaderVisual(_headerSelected, false);
    }

    private void SetHeaderVisual(bool selected, bool hovered)
    {
        _headerSelected = selected;
        _headerHovered = hovered;
        _headerStyle.BackgroundColor = selected ? MedicalChartPalette.ButtonSelected : hovered ? MedicalChartPalette.ButtonHover : MedicalChartPalette.Button;
        _headerStyle.BorderThickness = selected ? new Thickness(0, 2, 0, 2) : new Thickness(0);
        _headerStyle.BorderColor = MedicalChartPalette.Outline;
    }

    internal void SetOperation(SurgeryChartOperation entry, bool open)
    {
        if (_headerSelected != open)
            SetHeaderVisual(open, _headerHovered);
        Header.Pressed = open;
        if (_entry != entry || _headerCulture != _loc.DefaultCulture)
        {
            _entry = entry;
            _headerCulture = _loc.DefaultCulture;
            OperationName.Text = entry.Name;
            var stage = Loc.GetString($"arcane-surgery-chart-section-{entry.Section.ToString().ToLowerInvariant()}");
            Stage.Text = stage;
            IndicationLabel.Visible = entry.Indication != null;
            IndicationLabel.Text = entry.Indication is { } reason ? Loc.GetString(reason) : string.Empty;
            Header.ToolTip = entry.Indication != null
                ? $"{entry.Name} · {IndicationLabel.Text} · {stage}"
                : $"{entry.Name} · {stage}";
            var complete = entry.Next == null && !entry.ChooseStep;
            _stripe.BackgroundColor = complete ? CompleteColor : entry.Section switch
            {
                SurgeryChartSection.Started => StartedColor,
                SurgeryChartSection.Closing => ClosingColor,
                _ => AvailableColor,
            };
            OperationName.SetOnlyStyleClass(complete ? StyleClass.LabelWeak : StyleClass.LabelKeyText);
            OperationName.FontColorOverride = complete ? SurgeryChartWindow.ChartMuted : SurgeryChartWindow.ChartAccent;
            Status.Text = complete ? "✓" : entry.Done > 0 ? $"{entry.Done}/{entry.Total}" : string.Empty;
            Status.Visible = Status.Text.Length > 0;
            Status.SetOnlyStyleClass(complete ? StyleClass.StatusGood : StyleClass.StatusWarning);
            NextIcon.Visible = entry.Next?.Icon != null;
            NextIcon.Texture = entry.Next?.Icon;
            NextLabel.Visible = !complete;
            string hint;
            if (entry.Next is { } step)
            {
                var tool = step.GetToolName();
                NextLabel.Text = Loc.GetString("arcane-surgery-chart-next-tool", ("tool", tool));
                hint = Loc.GetString("arcane-surgery-chart-next", ("step", step.Name), ("tool", tool));
            }
            else
            {
                NextLabel.Text = entry.ChooseStep ? Loc.GetString("arcane-surgery-chart-choose-step") : string.Empty;
                hint = NextLabel.Text;
            }
            NextLabel.ToolTip = hint;
            NextIcon.ToolTip = hint;
        }

        Arrow.Text = open ? "▼" : "▶";
        Chain.Visible = open && _steps.Count != 0;
        if (!open)
            BlockReason.Visible = false;
    }

    internal void SetSteps(IReadOnlyList<SurgeryChartStep> data)
    {
        if (_steps.Count != data.Count)
        {
            Chain.DisposeAllChildren();
            _steps.Clear();
            _stepBoxes.Clear();
            _checks.Clear();
            _icons.Clear();
            _shownSteps.Clear();

            for (var i = 0; i < data.Count; i++)
            {
                if (i > 0)
                    Chain.AddChild(new Label { Text = "→", VerticalAlignment = VAlignment.Center, FontColorOverride = SurgeryChartWindow.ChartMuted });

                var box = new StyleBoxTexture { Texture = _idleStep };
                box.SetPatchMargin(StyleBox.Margin.All, 10);
                box.SetContentMarginOverride(StyleBox.Margin.All, 0);
                var button = new ContainerButton { SetSize = new Vector2(48, 48), StyleBoxOverride = box, ModulateSelfOverride = Color.White };
                var index = i;
                button.OnPressed += _ =>
                {
                    var step = _shownSteps[index];
                    if (step.Selectable)
                        OnStepSelected?.Invoke(step);
                };
                var icon = new TextureRect
                {
                    SetSize = new Vector2(32, 32),
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    HorizontalAlignment = HAlignment.Center,
                    VerticalAlignment = VAlignment.Center,
                };
                var check = new Label
                {
                    StyleClasses = { StyleClass.StatusGood },
                    HorizontalAlignment = HAlignment.Right,
                    VerticalAlignment = VAlignment.Bottom,
                    Margin = new Thickness(0, 0, 3, 2),
                };
                button.AddChild(icon);
                button.AddChild(check);

                _steps.Add(button);
                _stepBoxes.Add(box);
                _shownSteps.Add(default);
                _icons.Add(icon);
                _checks.Add(check);
                Chain.AddChild(button);
            }
        }

        var cultureChanged = _stepCulture != _loc.DefaultCulture;
        _stepCulture = _loc.DefaultCulture;
        string? reason = null;
        for (var i = 0; i < data.Count; i++)
        {
            var step = data[i];
            reason ??= step.Status == SurgeryChartStepStatus.Next ? step.Reason : null;
            if (!cultureChanged && _shownSteps[i] == step)
                continue;
            _shownSteps[i] = step;

            var button = _steps[i];
            // The button selects only an unordered step; the tool click still performs it.
            button.Disabled = !step.Selectable;
            Color? accent = step.Status switch
            {
                SurgeryChartStepStatus.Complete => AvailableColor.WithAlpha(0.7f),
                SurgeryChartStepStatus.Next when step.Reason != null => StartedColor,
                SurgeryChartStepStatus.Next when step.Selected => ClosingColor,
                SurgeryChartStepStatus.Next or SurgeryChartStepStatus.Active => Color.FromHex("#5D542B"),
                _ => null,
            };
            _stepBoxes[i].Texture = accent.HasValue ? _borderedStep : _idleStep;
            _stepBoxes[i].Modulate = accent ?? Color.FromHex("#030507");
            _icons[i].Texture = step.Info.Icon;
            _icons[i].Modulate = step.Status == SurgeryChartStepStatus.Complete ? Color.White.WithAlpha(0.5f) : Color.White;
            _checks[i].Text = step.Status switch
            {
                SurgeryChartStepStatus.Complete => "✓",
                SurgeryChartStepStatus.Satisfied => "○",
                SurgeryChartStepStatus.Active => "…",
                SurgeryChartStepStatus.Next when step.Selected => "◆",
                _ when step.Info.Icon == null => (i + 1).ToString(),
                _ => string.Empty,
            };
            var hint = Loc.GetString("arcane-surgery-chart-step-hint",
                ("step", step.Info.Name), ("stage", step.Stage), ("tool", step.Info.GetToolName()));
            var detail = step.Status switch
            {
                SurgeryChartStepStatus.Next => step.Reason,
                SurgeryChartStepStatus.Active => Loc.GetString("arcane-surgery-chart-step-active"),
                SurgeryChartStepStatus.Satisfied => Loc.GetString("arcane-surgery-chart-step-satisfied"),
                _ => null,
            };
            button.ToolTip = detail == null ? hint : $"{hint}\n{detail}";
        }

        Chain.Visible = data.Count != 0;
        BlockReason.Text = reason ?? string.Empty;
        BlockReason.ToolTip = reason;
        BlockReason.Visible = reason != null;
    }
}

internal enum ChartGroup : byte { Current, Closing, Indicated, Treatment, Organs, Limbs, Diagnostics, Other }

internal enum SurgeryChartSection : byte { Started, Incision, Cavity, Closing }

internal enum SurgeryChartStepStatus : byte { Locked, Next, Active, Complete, Satisfied }

internal readonly record struct SurgeryChartOperation(
    EntProtoId Id, string Name, int Priority, SurgeryChartSection Section, int Done, int Total, SurgeryChartStepInfo? Next,
    bool ChooseStep, ChartGroup Group, LocId? Indication);

internal readonly record struct SurgeryChartStepInfo(
    EntProtoId Id, string Name, IReadOnlyList<(LocId Key, BaseSurgeryToolComponent Fallback)> Tools, Texture? Icon)
{
    public string GetToolName()
    {
        string? name = null;
        foreach (var (key, fallback) in Tools)
        {
            var tool = Loc.TryGetString(key, out var localized) ? localized : fallback.ToolName;
            name = name == null
                ? tool
                : Loc.GetString("arcane-surgery-chart-tool-list", ("first", name), ("second", tool));
        }

        return name ?? Loc.GetString("arcane-surgery-chart-no-tool");
    }
}

internal readonly record struct SurgeryChartStep(
    EntProtoId Surgery, SurgeryChartStepInfo Info, string Stage, SurgeryChartStepStatus Status, string? Reason,
    bool Selectable, bool Selected);
