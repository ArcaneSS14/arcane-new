using Content.Client._Arcane.Medical;
using System.Globalization;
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
    private static readonly Color BlockedColor = Color.FromHex("#FFCB61");
    private static readonly Color ClosingColor = Color.FromHex("#4FA3E0");
    private static readonly Color CompleteColor = Color.FromHex("#3E6B47");

    [Dependency] private IResourceCache _resCache = default!;
    [Dependency] private ILocalizationManager _loc = default!;

    private readonly List<(ContainerButton Button, StyleBoxTexture Box, TextureRect Icon, Label Marker)> _steps = new();
    private readonly Texture _borderedStep;
    private readonly List<SurgeryChartStep> _shownSteps = new();
    private readonly StyleBoxFlat _stripe = new();
    private readonly StyleBoxFlat _headerStyle = new(MedicalChartPalette.Button);
    private SurgeryChartOperation? _entry;
    private CultureInfo? _headerCulture;
    private string _nextHint = string.Empty;
    private CultureInfo? _stepCulture;
    private bool _headerSelected;
    private bool _headerHovered;

    internal event Action<SurgeryChartStep>? OnStepSelected;

    public SurgeryChartRow()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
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
            ActionLabel.Visible = entry.Action != null;
            ActionLabel.Text = entry.Action is { } action ? Loc.GetString(action) : string.Empty;
            IndicationLabel.Visible = entry.Indication != null;
            IndicationLabel.Text = entry.Indication is { } reason ? Loc.GetString(reason) : string.Empty;
            Header.ToolTip = entry.Indication != null
                ? $"{entry.Description} · {IndicationLabel.Text}"
                : entry.Description;
            var complete = entry.Next == null && !entry.ChooseStep;
            _stripe.BackgroundColor = complete ? CompleteColor : entry.Group switch
            {
                ChartGroup.Indicated => StartedColor,
                ChartGroup.Closing => ClosingColor,
                ChartGroup.Current => MedicalChartPalette.Outline,
                _ => MedicalChartPalette.Divider,
            };
            OperationName.SetOnlyStyleClass(complete ? StyleClass.LabelWeak : StyleClass.LabelKeyText);
            OperationName.FontColorOverride = complete ? MedicalChartPalette.Muted :
                open ? MedicalChartPalette.Accent : MedicalChartPalette.Text;
            Status.Text = $"{entry.Done}/{entry.Total}";
            Status.SetOnlyStyleClass(complete ? StyleClass.StatusGood : StyleClass.StatusWarning);
            _nextHint = entry.Next is { } step
                ? Loc.GetString("arcane-surgery-chart-next", ("step", step.Name), ("tool", step.GetToolName()))
                : entry.ChooseStep ? Loc.GetString("arcane-surgery-chart-choose-step") : string.Empty;
            NextLabel.Text = _nextHint;
            NextLabel.ToolTip = _nextHint;
        }

        Arrow.Text = open ? "▼" : "▶";
        Arrow.Visible = open || entry.Group == ChartGroup.Closing;
        Stripe.Visible = open || entry.Group is ChartGroup.Closing or ChartGroup.Indicated;
        Status.Visible = open || entry.Next == null && !entry.ChooseStep;
        NextLabel.Visible = open && (entry.Next != null || entry.ChooseStep);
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
            _shownSteps.Clear();

            for (var i = 0; i < data.Count; i++)
            {
                var box = new StyleBoxTexture { Texture = _borderedStep };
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
                    SetSize = new Vector2(40, 40),
                    Stretch = TextureRect.StretchMode.KeepAspectCentered,
                    HorizontalAlignment = HAlignment.Center,
                    VerticalAlignment = VAlignment.Center,
                };
                var marker = new Label
                {
                    StyleClasses = { StyleClass.StatusGood },
                    HorizontalAlignment = HAlignment.Right,
                    VerticalAlignment = VAlignment.Bottom,
                    Margin = new Thickness(0, 0, 3, 2),
                };
                button.AddChild(icon);
                button.AddChild(marker);

                _steps.Add((button, box, icon, marker));
                _shownSteps.Add(default);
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

            var (button, box, icon, marker) = _steps[i];
            // The button selects only an unordered step; the tool click still performs it.
            button.Disabled = !step.Selectable;
            box.Modulate = step.Status switch
            {
                SurgeryChartStepStatus.Complete => AvailableColor.WithAlpha(0.7f),
                SurgeryChartStepStatus.Next when step.Reason != null => BlockedColor,
                SurgeryChartStepStatus.Next => MedicalChartPalette.Accent,
                SurgeryChartStepStatus.Active => MedicalChartPalette.Outline,
                _ => MedicalChartPalette.Divider,
            };
            icon.Texture = step.Info.Icon;
            icon.Modulate = step.Status switch
            {
                SurgeryChartStepStatus.Complete => Color.White.WithAlpha(0.6f),
                SurgeryChartStepStatus.Locked or SurgeryChartStepStatus.Satisfied => Color.White.WithAlpha(0.75f),
                _ => Color.White,
            };
            marker.Text = step.Status switch
            {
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
        if (_entry?.Next is { } next)
            NextLabel.Text = reason == null ? _nextHint : next.Name;
        if (reason != null && (BlockReason.ToolTip != reason || cultureChanged))
        {
            BlockReason.SetMessage(reason, Color.FromHex("#E0BC77"));
            BlockReason.ToolTip = reason;
        }
        BlockReason.Visible = reason != null;
    }
}

internal enum ChartGroup : byte { Current, Closing, Indicated, Treatment, Organs, Implants, Cavities, Limbs, Diagnostics, Other }

internal enum SurgeryChartStepStatus : byte { Locked, Next, Active, Complete, Satisfied }

internal readonly record struct SurgeryChartOperation(
    EntProtoId Id, string Name, string Description, LocId? Action, int Priority, int Done, int Total, SurgeryChartStepInfo? Next,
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
