using Robust.Shared.Configuration;

namespace Content.Client._Arcane.Administration.UI;

/// <summary>
/// Local appearance preferences for the admin menu; these do not affect permissions or commands.
/// </summary>
[CVarDefs]
public static class AdminMenuStyle
{
    public static readonly CVarDef<bool> ShowIcons =
        CVarDef.Create("admin.menu_icons", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
