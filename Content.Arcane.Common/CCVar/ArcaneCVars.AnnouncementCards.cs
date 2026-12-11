using Robust.Shared.Configuration;

namespace Content.Arcane.Common.CCVar;

public sealed partial class ArcaneCVars
{
    /// <summary>
    /// Default icon frame for announcement cards, including automatic station broadcasts.
    /// </summary>
    public static readonly CVarDef<bool> AnnouncementIconFrames =
        CVarDef.Create("chat.announcement_icon_frames", false, CVar.SERVER | CVar.REPLICATED);
}
