using System.Globalization;
using System.Linq;
using Content.Client.Localizations;
using Content.Goobstation.UIKit.UserInterface.Controls;
using Content.Shared.Chat;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Arcane.Chat.UI;

/// <summary>
/// Uses the standard dropdown with each option tinted like its chat badge.
/// </summary>
public sealed class AnnouncementPresetPicker : OptionButton
{
    private readonly Dictionary<ProtoId<AnnouncementPresetPrototype>, int> _indices = new();
    private readonly DynamicLocalizationManager _locale = IoCManager.Resolve<DynamicLocalizationManager>();
    private Color _itemAccent;

    public AnnouncementPresetPrototype? Preset => ItemCount == 0 ? null : (AnnouncementPresetPrototype) SelectedMetadata!;

    public AnnouncementPresetPicker()
    {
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

        Disabled = ItemCount == 0;
        OnItemSelected += args => SelectId(args.Id);
    }

    public void Suggest(AnnouncementKind kind)
    {
        if (_indices.TryGetValue(AnnouncementPresetPrototype.DefaultFor(kind), out var index))
            SelectId(index);
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _locale.CultureChanged += OnCultureChanged;
        RefreshLabels();
    }

    protected override void ExitedTree()
    {
        _locale.CultureChanged -= OnCultureChanged;
        base.ExitedTree();
    }

    private void OnCultureChanged(CultureInfo previous, CultureInfo current)
    {
        RefreshLabels();
    }

    private void RefreshLabels()
    {
        foreach (var id in _indices.Values)
        {
            var idx = GetIdx(id);
            if (GetItemMetadata(idx) is AnnouncementPresetPrototype preset)
                SetItemText(idx, Loc.GetString(preset.Badge));
        }
    }

    public override void ButtonOverride(Button button)
    {
        button.Label.FontColorOverride = AnnouncementCardStyle.Badge(_itemAccent);
    }
}
