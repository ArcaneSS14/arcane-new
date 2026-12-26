using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.Client._Arcane.Administration.UI;

/// <summary>
/// Switches the existing buttons between the compact grid and the icon layout without recreating them.
/// </summary>
public sealed class AdminActionGrid : GridContainer
{
    private readonly IConfigurationManager _config = IoCManager.Resolve<IConfigurationManager>();

    /// <summary>
    /// Number of columns in the original compact view of this tab.
    /// </summary>
    public int CompactColumns { get; set; } = 3;

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _config.OnValueChanged(AdminMenuStyle.ShowIcons, ApplyStyle, invokeImmediately: true);
    }

    protected override void ExitedTree()
    {
        _config.UnsubValueChanged(AdminMenuStyle.ShowIcons, ApplyStyle);
        base.ExitedTree();
    }

    private void ApplyStyle(bool showIcons)
    {
        Columns = showIcons ? 2 : CompactColumns;
        HSeparationOverride = showIcons ? 6 : null;
        VSeparationOverride = showIcons ? 5 : null;
        VerticalAlignment = showIcons ? VAlignment.Top : VAlignment.Stretch;

        foreach (var child in Children)
        {
            if (child is not Button button)
                continue;

            foreach (var decoration in button.Children)
            {
                if (decoration is AdminActionIcon icon)
                    icon.ApplyStyle(button, showIcons);
            }
        }
    }
}
