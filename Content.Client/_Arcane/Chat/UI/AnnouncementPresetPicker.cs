using System.Linq;
using Content.Goobstation.UIKit.UserInterface.Controls;
using Content.Shared.Chat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.Chat.UI;

/// <summary>
/// Presents the available announcement presets using the same palette as chat cards.
/// </summary>
public sealed class AnnouncementPresetPicker : OptionButton
{
    private readonly Dictionary<ProtoId<AnnouncementPresetPrototype>, int> _indices = new();
    private readonly StyleBoxFlat _frame = CreateFrame();
    private Color _itemAccent;
    private Color _selectedAccent;

    public AnnouncementPresetPrototype? Preset => ItemCount == 0 ? null : (AnnouncementPresetPrototype) SelectedMetadata!;

    public AnnouncementPresetPicker()
    {
        StyleBoxOverride = _frame;
        PrefixMargin = false;
        var prototypes = IoCManager.Resolve<IPrototypeManager>();
        foreach (var preset in prototypes.EnumeratePrototypes<AnnouncementPresetPrototype>()
                     .OrderBy(preset => preset.Order).ThenBy(preset => preset.ID, StringComparer.Ordinal))
        {
            var index = ItemCount;
            _itemAccent = preset.Accent;
            AddItem(Loc.GetString(preset.Badge), index);
            SetItemMetadata(index, preset);
            _indices.Add(preset.ID, index);
        }

        if (ItemCount > 0)
            SelectPreset(0);
        else
            Disabled = true;
        OnItemSelected += args => SelectPreset(args.Id);
    }

    public void Suggest(AnnouncementKind kind)
    {
        if (_indices.TryGetValue(AnnouncementPresetPrototype.DefaultFor(kind), out var index))
            SelectPreset(index);
    }

    public override void ButtonOverride(Button button)
    {
        var accent = _itemAccent;
        var frame = CreateFrame();
        SetColors(frame, accent);
        button.StyleBoxOverride = frame;
        button.Label.FontColorOverride = AnnouncementCardStyle.Badge(accent);
        button.TextAlign = Label.AlignMode.Left;
        button.Margin = new Thickness(0, 0, 0, 2);
        button.OnMouseEntered += _ => SetColors(frame, accent, true);
        button.OnMouseExited += _ => SetColors(frame, accent);
    }

    protected override void DrawModeChanged()
    {
        base.DrawModeChanged();
        // ContainerButton calls this before the derived fields are initialized.
        if (_frame != null)
            SetColors(_frame, _selectedAccent, DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed);
    }

    private void SelectPreset(int index)
    {
        Select(index);
        _selectedAccent = ((AnnouncementPresetPrototype) SelectedMetadata!).Accent;
        SetColors(_frame, _selectedAccent, DrawMode is DrawModeEnum.Hover or DrawModeEnum.Pressed);
    }

    private static StyleBoxFlat CreateFrame() => new()
    {
        BorderThickness = new Thickness(1),
        ContentMarginLeftOverride = 8,
        ContentMarginRightOverride = 8,
        ContentMarginTopOverride = 4,
        ContentMarginBottomOverride = 4,
    };

    private static void SetColors(StyleBoxFlat frame, Color accent, bool highlight = false)
    {
        frame.BackgroundColor = AnnouncementCardStyle.Background(accent, highlight);
        frame.BorderColor = AnnouncementCardStyle.Border(accent);
    }
}
