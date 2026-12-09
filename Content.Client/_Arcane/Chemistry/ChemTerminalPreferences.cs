using Robust.Shared.Configuration;

namespace Content.Client._Arcane.Chemistry;

/// <summary>Local bookmarks. Every terminal applies its own server-supplied catalog permissions.</summary>
[CVarDefs]
public static class ChemTerminalPreferences
{
    public static readonly CVarDef<string> Bookmarks =
        CVarDef.Create("chemistry.terminal_bookmarks", "", CVar.CLIENTONLY | CVar.ARCHIVE);
}
