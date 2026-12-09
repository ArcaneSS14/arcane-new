using System.Linq;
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

    public override void ButtonOverride(Button button)
    {
        button.Label.FontColorOverride = AnnouncementCardStyle.Badge(_itemAccent);
    }
}
