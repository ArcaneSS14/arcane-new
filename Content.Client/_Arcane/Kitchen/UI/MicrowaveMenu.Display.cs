using System.Globalization;
using Content.Client.Stylesheets;
using Content.Shared.Kitchen.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.Kitchen.UI;

public sealed partial class MicrowaveMenu
{
    private const int PresetCount = 6;
    private const int SecondsPerPreset = 5;
    private const int PresetsPerRow = 3;
    private static readonly Color StandbySegments = Color.FromHex("#79D3BE");
    private static readonly Color RunningSegments = Color.FromHex("#9BF4D8");
    private static readonly Color StandbyLamp = Color.FromHex("#171922");
    private static readonly Color BusyLamp = Color.FromHex("#332B1E");

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IResourceCache _resources = default!;

    private readonly Button[] _presets = new Button[PresetCount + 1];
    private readonly List<Button> _ingredientButtons = [];
    private readonly StyleBoxFlat _ingredientsBackground = new() { BackgroundColor = StandbyLamp };
    private EntityUid[] _contents = [];
    private bool _initializedGrid;
    private bool _isCooking;
    private TimeSpan _cookEndsAt;
    private long _displayedSeconds = -1;

    /// <summary>
    /// Requests the preset selected in the window. Only the server starts or changes the timer.
    /// </summary>
    internal event Action<int, uint>? OnCookTimeSelected;

    /// <summary>
    /// Requests ejection of the specific ingredient represented by the clicked tile.
    /// </summary>
    internal event Action<EntityUid>? OnIngredientPressed;

    private void InitializeDisplay()
    {
        var font = new VectorFont(_resources.GetResource<FontResource>(
            "/Fonts/_Arcane/DSEG/DSEG7Classic-Regular.ttf"), 36);
        UnlitSegments.FontOverride = font;
        Countdown.FontOverride = font;

        IngredientsPanel.PanelOverride = _ingredientsBackground;
        var group = new ButtonGroup();
        _presets[0] = InstantCookButton;
        InstantCookButton.Group = group;
        InstantCookButton.OnPressed += _ => OnCookTimeSelected?.Invoke(0, 0u);

        for (var index = 1; index <= PresetCount; index++)
        {
            var preset = index;
            var seconds = (uint) (preset * SecondsPerPreset);
            var button = new Button
            {
                Text = seconds.ToString(CultureInfo.InvariantCulture),
                TextAlign = Label.AlignMode.Center,
                Group = group,
                ToggleMode = true,
                HorizontalExpand = true,
                MinHeight = 28,
                Disabled = true,
                StyleClasses =
                {
                    StyleClass.ButtonJoinedVertical,
                    index == PresetsPerRow + 1 ? StyleClass.ButtonOpenRight : StyleClass.ButtonOpenBoth,
                },
            };

            _presets[preset] = button;
            button.OnPressed += _ => OnCookTimeSelected?.Invoke(preset, seconds);
            // Horizontal rows use the full parent width; a grid would discard leftover physical pixels.
            (index <= PresetsPerRow ? ShortTimeRow : LongTimeRow).AddChild(button);
        }

        InstantCookButton.Pressed = true;
        SetContents([]);
        UpdateCountdown(0);
    }

    /// <summary>
    /// Updates the window from the replicated microwave state without restarting the server's timer.
    /// </summary>
    internal void RefreshDisplay(EntityUid[] contents, MicrowaveUpdateUserInterfaceState state)
    {
        SetContents(contents);
        _isCooking = state.IsMicrowaveBusy;
        _cookEndsAt = state.CurrentCookTimeEnd;

        var hasContents = state.ContainedSolids.Length > 0;
        var disabled = _isCooking || !hasContents;
        foreach (var preset in _presets)
            preset.Disabled = disabled;

        foreach (var tile in _ingredientButtons)
            tile.Disabled = _isCooking;

        StartButton.Disabled = EjectButton.Disabled = disabled;
        _ingredientsBackground.BackgroundColor = _isCooking ? BusyLamp : StandbyLamp;
        Countdown.FontColorOverride = _isCooking ? RunningSegments : StandbySegments;
        CookingLabel.Visible = _isCooking;

        if (state.ActiveButtonIndex >= 0 && state.ActiveButtonIndex < _presets.Length)
            _presets[state.ActiveButtonIndex].Pressed = true;

        if (_isCooking)
            UpdateRemainingTime();
        else
            UpdateCountdown(state.CurrentCookTime);
    }

    private void SetContents(EntityUid[] contents)
    {
        if (_initializedGrid && _contents.AsSpan().SequenceEqual(contents))
            return;

        _contents = contents;
        IngredientsGrid.Children.Clear();
        _ingredientButtons.Clear();
        foreach (var ingredient in contents)
        {
            if (!_entities.TryGetComponent<MetaDataComponent>(ingredient, out var meta) || meta.Deleted)
                continue;

            IngredientsGrid.AddChild(CreateIngredientTile(ingredient, meta.EntityName));
        }

        IngredientsEmpty.Visible = IngredientsGrid.ChildCount == 0;
        _initializedGrid = IngredientsGrid.ChildCount == contents.Length;
    }

    private Control CreateIngredientTile(EntityUid ingredient, string name)
    {
        var cell = new Control { SetSize = new(65, 65), RectClipContent = true };
        var tile = new Button
        {
            ToolTip = name,
            StyleClasses = { StyleClass.ButtonOpenBoth },
        };

        tile.OnPressed += _ => OnIngredientPressed?.Invoke(ingredient);
        _ingredientButtons.Add(tile);
        cell.AddChild(tile);

        Control visual;
        if (_entities.HasComponent<SpriteComponent>(ingredient))
        {
            var sprite = new SpriteView { Stretch = SpriteView.StretchMode.Fill };
            sprite.SetEntity(ingredient);
            visual = sprite;
        }
        else if (_entities.TryGetComponent<IconComponent>(ingredient, out var icon))
        {
            visual = new TextureRect
            {
                Texture = _entities.System<SpriteSystem>().GetIcon(icon),
                Stretch = TextureRect.StretchMode.KeepAspectCentered,
            };
        }
        else
        {
            visual = new Label { Text = name, ClipText = true, Align = Label.AlignMode.Center };
        }

        visual.MouseFilter = MouseFilterMode.Ignore;
        // Draw above the button so its text padding doesn't shrink item previews.
        visual.Margin = new Thickness(4);
        cell.AddChild(visual);
        return cell;
    }

    private void UpdateRemainingTime()
    {
        var remaining = _cookEndsAt - _timing.CurTime;
        UpdateCountdown(Math.Max(0, (long) Math.Ceiling(remaining.TotalSeconds)));
    }

    private void UpdateCountdown(long seconds)
    {
        if (_displayedSeconds == seconds)
            return;

        _displayedSeconds = seconds;
        var minutes = (seconds / 60).ToString("00", CultureInfo.InvariantCulture);
        var text = minutes + ":" + (seconds % 60).ToString("00", CultureInfo.InvariantCulture);
        var background = new string('8', minutes.Length) + ":88";
        if (UnlitSegments.Text != background)
            UnlitSegments.Text = background;

        Countdown.Text = text;
    }
}
